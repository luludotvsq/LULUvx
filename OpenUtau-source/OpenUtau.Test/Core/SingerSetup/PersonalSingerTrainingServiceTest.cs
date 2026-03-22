#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerTrainingServiceTest : IDisposable {
        readonly string tempRoot;
        readonly string datasetRoot;
        readonly string runtimeRoot;
        readonly string weightRoot;
        readonly SingerSetupSessionStore sessionStore;

        public PersonalSingerTrainingServiceTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-training-service-test-" + Guid.NewGuid().ToString("N"));
            datasetRoot = Path.Combine(tempRoot, "dataset");
            runtimeRoot = Path.Combine(tempRoot, "runtime");
            weightRoot = Path.Combine(runtimeRoot, "weights");
            Directory.CreateDirectory(tempRoot);
            Directory.CreateDirectory(datasetRoot);
            Directory.CreateDirectory(weightRoot);
            File.WriteAllText(Path.Combine(datasetRoot, "input.wav"), "wav");
            sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "sessions"));
            CreateRuntimeLayout();
        }

        [Fact]
        public void PrepareTrainingWorkspaceCreatesConfigAndCheckpoint() {
            var session = CreatePreparedSession();
            var service = CreateService(new FakeProcessRunner(), new StubBackendProbe());

            var result = service.PrepareTrainingWorkspace(session);

            Assert.True(File.Exists(result.Plan.ConfigPath));
            Assert.True(File.Exists(result.Plan.PlanPath));
            Assert.Equal(result.Plan.ExperimentDirectory, session.TrainingExperimentPath);
            Assert.True(session.HasCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared));
        }

        [Fact]
        public async Task CreateTrainingFileListBuildsEntriesAndMutePadding() {
            var session = CreatePreparedSession();
            var service = CreateService(new FakeProcessRunner(weightRoot), new StubBackendProbe());

            var result = await service.CreateTrainingFileListAsync(session);
            var lines = File.ReadAllLines(result.Plan.FileListPath);

            Assert.True(session.HasCheckpoint(SingerSetupCheckpointNames.TrainingFileListCreated));
            Assert.Contains(lines, line => line.Contains("clip01.wav"));
            Assert.Equal(3, lines.Length);
            Assert.Equal(2, lines.Count(line => line.Contains("mute40k.wav")));
        }

        [Fact]
        public async Task TrainModelMarksModelCheckpointWhenWeightsFileIsCreated() {
            var session = CreatePreparedSession();
            var processRunner = new FakeProcessRunner(weightRoot);
            var service = CreateService(processRunner, new StubBackendProbe(new RvcTrainingBackendAvailability {
                HasCuda = true,
                CudaDeviceCount = 1,
            }));

            var result = await service.TrainModelAsync(session);

            Assert.True(session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained));
            Assert.Equal(Path.Combine(weightRoot, $"{result.Plan.ExperimentName}.pth"), session.TrainedModelPath);
            Assert.True(File.Exists(session.TrainedModelPath));
            Assert.Contains("-te", processRunner.LastTrainingArguments);
            Assert.Contains("100", processRunner.LastTrainingArguments);
            Assert.Contains("-se", processRunner.LastTrainingArguments);
        }

        [Fact]
        public async Task TrainModelAsyncClearsResumeArtifactsBeforeRestartingTraining() {
            var session = CreatePreparedSession();
            var processRunner = new FakeProcessRunner(weightRoot);
            var service = CreateService(processRunner, new StubBackendProbe(new RvcTrainingBackendAvailability {
                HasCuda = true,
                CudaDeviceCount = 1,
            }));

            var prepared = service.PrepareTrainingWorkspace(session);
            var generatorCheckpoint = Path.Combine(prepared.Plan.ExperimentDirectory, "G_50.pth");
            var discriminatorCheckpoint = Path.Combine(prepared.Plan.ExperimentDirectory, "D_50.pth");
            var staleExport = Path.Combine(weightRoot, $"{prepared.Plan.ExperimentName}-old.pth");
            File.WriteAllText(generatorCheckpoint, "generator");
            File.WriteAllText(discriminatorCheckpoint, "discriminator");
            File.WriteAllText(staleExport, "stale");
            processRunner.ResumeArtifactsToVerify = new[] {
                generatorCheckpoint,
                discriminatorCheckpoint,
                staleExport,
            };

            await service.TrainModelAsync(session);

            Assert.True(processRunner.ResumeArtifactsClearedAtTrainingStart);
            Assert.False(File.Exists(generatorCheckpoint));
            Assert.False(File.Exists(discriminatorCheckpoint));
            Assert.False(File.Exists(staleExport));
        }

        [Fact]
        public async Task RunPreprocessAsyncSavesTechnicalDetailsAndThrowsFriendlyFailureWhenNoClipsAreCreated() {
            var session = CreatePreparedSession();
            var service = CreateService(
                new FakeProcessRunner(
                    skipPreprocessOutputs: true,
                    preprocessLogTail: "RuntimeError: Failed to load audio: unable to open database file"),
                new StubBackendProbe());

            var exception = await Assert.ThrowsAsync<SingerSetupUserFacingException>(() => service.RunPreprocessAsync(session));

            Assert.Equal("I hit a snag while preparing your Stage 1 training clips", exception.UserTitle);
            Assert.Contains("unable to open database file", exception.TechnicalDetails);
            Assert.Contains("unable to open database file", sessionStore.TryLoad(session.SessionId)!.LastError);
        }

        [Fact]
        public async Task TrainModelAsyncSavesTrainingTracebackAndThrowsFriendlyFailureWhenRuntimeFails() {
            var session = CreatePreparedSession();
            var service = CreateService(
                new FakeProcessRunner(
                    trainingExitCode: 1,
                    trainingStandardError: string.Join("\n", new[] {
                        "Traceback (most recent call last):",
                        "  File \"train_nsf_sim_cache_sid_load_pretrain.py\", line 52, in <module>",
                        "FileNotFoundError: [Errno 2] No such file or directory: './i18n/en_US.json'",
                    })),
                new StubBackendProbe(new RvcTrainingBackendAvailability {
                    HasCuda = true,
                    CudaDeviceCount = 1,
                }));

            var exception = await Assert.ThrowsAsync<SingerSetupUserFacingException>(() => service.TrainModelAsync(session));

            Assert.Equal("I hit a snag while training your Stage 1 voice model", exception.UserTitle);
            Assert.Contains("i18n/en_US.json", exception.TechnicalDetails);
            Assert.Contains("i18n/en_US.json", sessionStore.TryLoad(session.SessionId)!.LastError);
        }

        [Fact]
        public async Task RunFeatureExtractionAsyncFailsEarlyWhenFeatureOutputsCollapse() {
            var session = CreatePreparedSession();
            var service = CreateService(
                new FakeProcessRunner(weightRoot, preprocessClipCount: 2, featureFileCount: 1),
                new StubBackendProbe());

            var exception = await Assert.ThrowsAsync<SingerSetupUserFacingException>(() => service.RunFeatureExtractionAsync(session));

            Assert.Equal("I hit a snag while preparing your Stage 1 voice model", exception.UserTitle);
            Assert.Contains("only produced 1 usable feature file(s) for 2 prepared clip(s)", exception.TechnicalDetails);
            Assert.Contains("only produced 1 usable feature file(s) for 2 prepared clip(s)", sessionStore.TryLoad(session.SessionId)!.LastError);
        }

        PersonalSingerTrainingService CreateService(
            IExternalProcessRunner processRunner,
            IRvcTrainingBackendProbe backendProbe) {
            return new PersonalSingerTrainingService(
                sessionStore: sessionStore,
                runtimeResolver: new StubRuntimeResolver(CreateRuntimeInfo()),
                backendProbe: backendProbe,
                trainingBackendPolicy: new DefaultTrainingBackendPolicy(new StubEnvironment()),
                processRunner: processRunner);
        }

        SingerSetupSession CreatePreparedSession() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = "Test Singer";
            session.PreparedDatasetPath = datasetRoot;
            session.MarkCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
            sessionStore.Save(session);
            return session;
        }

        RvcTrainingRuntimeInfo CreateRuntimeInfo() {
            return new RvcTrainingRuntimeInfo {
                VendorSource = runtimeRoot,
                PythonExePath = Path.Combine(runtimeRoot, "python.exe"),
                FfmpegPath = Path.Combine(runtimeRoot, "ffmpeg.exe"),
                ConfigRoot = Path.Combine(runtimeRoot, "configs"),
                HubertPath = Path.Combine(runtimeRoot, "hubert_base.pt"),
                RmvpePath = Path.Combine(runtimeRoot, "rmvpe.pt"),
                WeightRoot = weightRoot,
                LogRoot = Path.Combine(runtimeRoot, "logs"),
                MuteRoot = Path.Combine(runtimeRoot, "logs", "mute"),
                PreprocessScriptPath = Path.Combine(runtimeRoot, "trainset_preprocess_pipeline_print.py"),
                ExtractF0ScriptPath = Path.Combine(runtimeRoot, "extract_f0_print.py"),
                ExtractFeatureScriptPath = Path.Combine(runtimeRoot, "extract_feature_print.py"),
                TrainScriptPath = Path.Combine(runtimeRoot, "train_nsf_sim_cache_sid_load_pretrain.py"),
            };
        }

        void CreateRuntimeLayout() {
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "configs"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "i18n"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "logs", "mute", "0_gt_wavs"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "logs", "mute", "2a_f0"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "logs", "mute", "2b-f0nsf"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "logs", "mute", "3_feature768"));
            File.WriteAllText(Path.Combine(runtimeRoot, "configs", "40k.json"), "{}");
            File.WriteAllText(Path.Combine(runtimeRoot, "i18n", "en_US.json"), "{}");
            File.WriteAllText(Path.Combine(runtimeRoot, "python.exe"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "ffmpeg.exe"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "hubert_base.pt"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "rmvpe.pt"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "trainset_preprocess_pipeline_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "extract_f0_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "extract_feature_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "train_nsf_sim_cache_sid_load_pretrain.py"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "logs", "mute", "0_gt_wavs", "mute40k.wav"), "mute");
            File.WriteAllText(Path.Combine(runtimeRoot, "logs", "mute", "2a_f0", "mute.wav.npy"), "mute");
            File.WriteAllText(Path.Combine(runtimeRoot, "logs", "mute", "2b-f0nsf", "mute.wav.npy"), "mute");
            File.WriteAllText(Path.Combine(runtimeRoot, "logs", "mute", "3_feature768", "mute.npy"), "mute");
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubRuntimeResolver : IRvcTrainingRuntimeResolver {
            readonly RvcTrainingRuntimeInfo runtime;

            public StubRuntimeResolver(RvcTrainingRuntimeInfo runtime) {
                this.runtime = runtime;
            }

            public RvcTrainingRuntimeInfo ResolveRuntime() => runtime;
            public IReadOnlyList<string> GetRootCandidates() => new[] { runtime.VendorSource };
        }

        sealed class StubEnvironment : IProductEnvironment {
            public ProductPlatformKind Platform => ProductPlatformKind.Windows;
            public string RootPath => tempRootValue;
            public string DataPath => tempRootValue;
            public string CachePath => tempRootValue;
            public string DependencyPath => tempRootValue;

            static readonly string tempRootValue = Path.Combine(Path.GetTempPath(), "luluvx-rvc-training-env");
        }

        sealed class StubBackendProbe : IRvcTrainingBackendProbe {
            readonly RvcTrainingBackendAvailability availability;

            public StubBackendProbe(RvcTrainingBackendAvailability? availability = null) {
                this.availability = availability ?? new RvcTrainingBackendAvailability {
                    HasMps = true,
                };
            }

            public Task<RvcTrainingBackendAvailability> ProbeAsync(
                RvcTrainingRuntimeInfo runtime,
                CancellationToken cancellationToken = default) {
                return Task.FromResult(availability);
            }
        }

        sealed class FakeProcessRunner : IExternalProcessRunner {
            readonly string weightRoot;
            readonly bool skipPreprocessOutputs;
            readonly string preprocessLogTail;
            readonly int trainingExitCode;
            readonly string trainingStandardError;
            readonly int preprocessClipCount;
            readonly int featureFileCount;

            public FakeProcessRunner(
                string? weightRoot = null,
                bool skipPreprocessOutputs = false,
                string preprocessLogTail = "",
                int trainingExitCode = 0,
                string trainingStandardError = "",
                int preprocessClipCount = 1,
                int featureFileCount = 1) {
                this.weightRoot = weightRoot ?? string.Empty;
                this.skipPreprocessOutputs = skipPreprocessOutputs;
                this.preprocessLogTail = preprocessLogTail;
                this.trainingExitCode = trainingExitCode;
                this.trainingStandardError = trainingStandardError;
                this.preprocessClipCount = preprocessClipCount;
                this.featureFileCount = featureFileCount;
            }

            public IReadOnlyList<string> LastTrainingArguments { get; private set; } = Array.Empty<string>();
            public IReadOnlyList<string> ResumeArtifactsToVerify { get; set; } = Array.Empty<string>();
            public bool ResumeArtifactsClearedAtTrainingStart { get; private set; }

            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var script = Path.GetFileName(request.Arguments.FirstOrDefault() ?? string.Empty);
                switch (script) {
                    case "trainset_preprocess_pipeline_print.py":
                        CreatePreprocessOutputs(request.Arguments[4]);
                        break;
                    case "extract_f0_print.py":
                        CreatePitchOutputs(request.Arguments[1]);
                        break;
                    case "extract_feature_print.py":
                        CreateFeatureOutputs(request.Arguments[4], request.Arguments[5]);
                        break;
                    case "train_nsf_sim_cache_sid_load_pretrain.py":
                        LastTrainingArguments = request.Arguments.ToArray();
                        ResumeArtifactsClearedAtTrainingStart = ResumeArtifactsToVerify.All(path => !File.Exists(path));
                        if (trainingExitCode != 0) {
                            return Task.FromResult(new ProcessExecutionResult {
                                ExitCode = trainingExitCode,
                                StandardOutput = string.Empty,
                                StandardError = trainingStandardError,
                            });
                        }
                        var experimentName = FindArgumentValue(request.Arguments, "-e");
                        Directory.CreateDirectory(weightRoot);
                        File.WriteAllText(Path.Combine(weightRoot, $"{experimentName}.pth"), "model");
                        break;
                }
                return Task.FromResult(new ProcessExecutionResult {
                    ExitCode = 0,
                    StandardOutput = "ok",
                    StandardError = string.Empty,
                });
            }

            void CreatePreprocessOutputs(string experimentRoot) {
                Directory.CreateDirectory(Path.Combine(experimentRoot, "0_gt_wavs"));
                Directory.CreateDirectory(Path.Combine(experimentRoot, "1_16k_wavs"));
                if (!string.IsNullOrWhiteSpace(preprocessLogTail)) {
                    File.WriteAllText(Path.Combine(experimentRoot, "preprocess.log"), preprocessLogTail);
                }
                if (skipPreprocessOutputs) {
                    return;
                }
                for (var i = 1; i <= preprocessClipCount; i++) {
                    var fileName = $"clip{i:00}.wav";
                    File.WriteAllText(Path.Combine(experimentRoot, "0_gt_wavs", fileName), "wav");
                    File.WriteAllText(Path.Combine(experimentRoot, "1_16k_wavs", fileName), "wav");
                }
            }

            void CreatePitchOutputs(string experimentRoot) {
                Directory.CreateDirectory(Path.Combine(experimentRoot, "2a_f0"));
                Directory.CreateDirectory(Path.Combine(experimentRoot, "2b-f0nsf"));
                for (var i = 1; i <= preprocessClipCount; i++) {
                    var fileName = $"clip{i:00}.wav.npy";
                    File.WriteAllText(Path.Combine(experimentRoot, "2a_f0", fileName), "f0");
                    File.WriteAllText(Path.Combine(experimentRoot, "2b-f0nsf", fileName), "f0nsf");
                }
            }

            void CreateFeatureOutputs(string experimentRoot, string version) {
                var directory = version == "v1" ? "3_feature256" : "3_feature768";
                Directory.CreateDirectory(Path.Combine(experimentRoot, directory));
                for (var i = 1; i <= featureFileCount; i++) {
                    File.WriteAllText(Path.Combine(experimentRoot, directory, $"clip{i:00}.npy"), "feat");
                }
            }

            static string FindArgumentValue(IReadOnlyList<string> arguments, string flag) {
                for (var i = 0; i < arguments.Count - 1; i++) {
                    if (arguments[i] == flag) {
                        return arguments[i + 1];
                    }
                }
                throw new InvalidOperationException($"Argument {flag} was not provided.");
            }
        }
    }
}
