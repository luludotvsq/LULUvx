#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerPackageBuildServiceTest : IDisposable {
        readonly string tempRoot;

        public PersonalSingerPackageBuildServiceTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-full-package-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public async Task RunAsyncReusesStarterSubsetWorkForFullBuild() {
            var sourceSingerRoot = CreateSourceSingerRoot();
            var modelPath = Path.Combine(tempRoot, "weights", "voice.pth");
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            File.WriteAllText(modelPath, "model");

            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "SessionStore"));
            var runtimeResolver = new StubRuntimeResolver(tempRoot);
            var processRunner = new StubProcessRunner();
            var setupPaths = new StubSingerSetupPaths(Path.Combine(tempRoot, "SingerSetup"), Path.Combine(tempRoot, "InstalledSingers"));
            var batchConverter = new RvcBatchConverter(
                processRunner: processRunner,
                runtimeResolver: runtimeResolver,
                ffmpegLocator: new StubFfmpegLocator(null));

            var starterPoc = new PersonalSingerProofOfConcept(
                sessionStore: sessionStore,
                batchConverter: batchConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var starter = await starterPoc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            });

            Assert.Equal(1, processRunner.Requests.Count);

            var fullBuilder = new PersonalSingerPackageBuildService(
                sessionStore: sessionStore,
                batchConverter: batchConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var full = await fullBuilder.RunAsync(new PersonalSingerPackageBuildRequest {
                SessionId = starter.Session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
            });

            Assert.Equal(2, processRunner.Requests.Count);
            Assert.Equal(3, full.ConvertedItems.Count);
            Assert.All(full.ConvertedItems, item => Assert.Equal("completed", item.Status));
            Assert.True(full.Session.HasCheckpoint(SingerSetupCheckpointNames.FullConversionManifestCreated));
            Assert.True(full.Session.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted));
            Assert.Equal(SingerSetupOnboardingStageNames.Completed, full.Session.OnboardingStage);
            Assert.True(Directory.Exists(full.InstalledSingerPath));
            Assert.Contains("name=Test Singer", File.ReadAllText(Path.Combine(full.InstalledSingerPath, "character.txt")));
        }

        [Fact]
        public async Task RunAsyncLeavesSessionResumableWhenCanceledMidBuild() {
            var sourceSingerRoot = CreateSourceSingerRoot(includeFalsetto: true);
            var modelPath = Path.Combine(tempRoot, "weights", "voice.pth");
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            File.WriteAllText(modelPath, "model");

            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "SessionStore"));
            var runtimeResolver = new StubRuntimeResolver(tempRoot);
            var setupPaths = new StubSingerSetupPaths(Path.Combine(tempRoot, "SingerSetup"), Path.Combine(tempRoot, "InstalledSingers"));
            var starterRunner = new StubProcessRunner();
            var starterConverter = new RvcBatchConverter(
                processRunner: starterRunner,
                runtimeResolver: runtimeResolver,
                ffmpegLocator: new StubFfmpegLocator(null));
            var starterPoc = new PersonalSingerProofOfConcept(
                sessionStore: sessionStore,
                batchConverter: starterConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var starter = await starterPoc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = false,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            });

            var cancelableRunner = new CancelableProcessRunner();
            var cancelableConverter = new RvcBatchConverter(
                processRunner: cancelableRunner,
                runtimeResolver: runtimeResolver,
                ffmpegLocator: new StubFfmpegLocator(null));
            var fullBuilder = new PersonalSingerPackageBuildService(
                sessionStore: sessionStore,
                batchConverter: cancelableConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            using var cancellation = new CancellationTokenSource();

            var task = fullBuilder.RunAsync(new PersonalSingerPackageBuildRequest {
                SessionId = starter.Session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
            }, cancellation.Token);

            Assert.True(SpinWait.SpinUntil(() => cancelableRunner.StartedPendingItem, TimeSpan.FromSeconds(2)));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await task);

            var savedSession = sessionStore.TryLoad(starter.Session.SessionId);
            Assert.NotNull(savedSession);
            Assert.Equal(string.Empty, savedSession!.LastError);
            Assert.Equal(SingerSetupOnboardingStageNames.Stage2InProgress, savedSession.OnboardingStage);
            Assert.True(savedSession.HasCheckpoint(SingerSetupCheckpointNames.FullConversionManifestCreated));
            Assert.False(savedSession.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted));

            var manifestPath = Path.Combine(savedSession.WorkingDirectory, "full-singer-manifest.json");
            Assert.True(File.Exists(manifestPath));
            var manifest = System.Text.Json.JsonSerializer.Deserialize<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath))
                ?? Array.Empty<RvcBatchConversionItem>();
            Assert.Equal(4, manifest.Length);
            Assert.Equal(3, manifest.Count(item => string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase)));
            Assert.Single(manifest.Where(item => string.Equals(item.Status, "pending", StringComparison.OrdinalIgnoreCase)));

            var resumeRunner = new StubProcessRunner();
            var resumeConverter = new RvcBatchConverter(
                processRunner: resumeRunner,
                runtimeResolver: runtimeResolver,
                ffmpegLocator: new StubFfmpegLocator(null));
            var resumedBuilder = new PersonalSingerPackageBuildService(
                sessionStore: sessionStore,
                batchConverter: resumeConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var resumed = await resumedBuilder.RunAsync(new PersonalSingerPackageBuildRequest {
                SessionId = starter.Session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
            });

            Assert.Single(resumeRunner.Requests);
            Assert.Equal(4, resumed.ConvertedItems.Count);
            Assert.All(resumed.ConvertedItems, item => Assert.Equal("completed", item.Status));
            Assert.True(resumed.Session.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted));
            Assert.True(resumed.Session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered));
            Assert.Equal(SingerSetupOnboardingStageNames.Completed, resumed.Session.OnboardingStage);
            Assert.True(Directory.Exists(resumed.InstalledSingerPath));
        }

        [Fact]
        public async Task RunAsyncRefreshesUploadedPortraitWhenReusingPackageRoot() {
            var sourceSingerRoot = CreateSourceSingerRoot();
            var modelPath = Path.Combine(tempRoot, "weights", "voice.pth");
            var uploadedPortraitPath = Path.Combine(tempRoot, "uploaded", "portrait.png");
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(uploadedPortraitPath)!);
            File.WriteAllText(modelPath, "model");
            File.WriteAllBytes(uploadedPortraitPath, new byte[] { 9, 8, 7, 6 });

            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "SessionStore"));
            var runtimeResolver = new StubRuntimeResolver(tempRoot);
            var setupPaths = new StubSingerSetupPaths(Path.Combine(tempRoot, "SingerSetup"), Path.Combine(tempRoot, "InstalledSingers"));
            var batchConverter = new RvcBatchConverter(
                processRunner: new StubProcessRunner(),
                runtimeResolver: runtimeResolver,
                ffmpegLocator: new StubFfmpegLocator(null));

            var starterPoc = new PersonalSingerProofOfConcept(
                sessionStore: sessionStore,
                batchConverter: batchConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var starter = await starterPoc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = false,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            });

            var fullBuilder = new PersonalSingerPackageBuildService(
                sessionStore: sessionStore,
                batchConverter: batchConverter,
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);
            var full = await fullBuilder.RunAsync(new PersonalSingerPackageBuildRequest {
                SessionId = starter.Session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                PortraitPath = uploadedPortraitPath,
                RegisterSinger = true,
            });

            Assert.True(File.Exists(Path.Combine(full.InstalledSingerPath, "portrait.png")));
            Assert.Equal(
                File.ReadAllBytes(uploadedPortraitPath),
                File.ReadAllBytes(Path.Combine(full.InstalledSingerPath, "portrait.png")));
            Assert.Contains("image=portrait.png", File.ReadAllText(Path.Combine(full.InstalledSingerPath, "character.txt")));
            Assert.Contains("portrait.png", File.ReadAllText(Path.Combine(full.InstalledSingerPath, "character.yaml")));
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        string CreateSourceSingerRoot(bool includeFalsetto = false) {
            var root = Path.Combine(tempRoot, "SourceSinger");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "character.txt"), "name=LULU");
            File.WriteAllText(Path.Combine(root, "oto.ini"), string.Empty);
            File.WriteAllText(Path.Combine(root, "character.yaml"), "name: LULU");
            File.WriteAllBytes(Path.Combine(root, "portrait.jpg"), new byte[] { 1, 2, 3, 4 });
            WriteWave(Path.Combine(root, "A3", "a.wav"), 44100);
            WriteWave(Path.Combine(root, "Power", "b.wav"), 44100);
            WriteWave(Path.Combine(root, "Whisper", "c.wav"), 44100);
            if (includeFalsetto) {
                WriteWave(Path.Combine(root, "Falsetto", "d.wav"), 44100);
            }
            return root;
        }

        static void WriteWave(string path, int sampleRate) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, 16, 1));
            writer.Write(new byte[sampleRate / 10 * 2], 0, sampleRate / 10 * 2);
        }

        static string GetArgumentValue(IReadOnlyList<string> args, string key) {
            for (var i = 0; i < args.Count - 1; i++) {
                if (string.Equals(args[i], key, StringComparison.Ordinal)) {
                    return args[i + 1];
                }
            }
            throw new InvalidOperationException($"Missing argument {key}");
        }

        static BatchRequestManifest LoadBatchManifest(IReadOnlyList<string> args) {
            var manifestPath = GetArgumentValue(args, "--request-manifest");
            return JsonSerializer.Deserialize<BatchRequestManifest>(File.ReadAllText(manifestPath))
                ?? throw new InvalidOperationException("The batch request manifest could not be read.");
        }

        static void AppendProgressEvent(string progressPath, string eventType, string relativePath, string error = "") {
            Directory.CreateDirectory(Path.GetDirectoryName(progressPath)!);
            using var writer = new StreamWriter(progressPath, append: true);
            writer.WriteLine(JsonSerializer.Serialize(new Dictionary<string, string> {
                ["event_type"] = eventType,
                ["relative_path"] = relativePath,
                ["error"] = error,
            }));
        }

        sealed class StubProcessRunner : IExternalProcessRunner {
            public List<ProcessExecutionRequest> Requests { get; } = new();

            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                Requests.Add(request);
                var manifest = LoadBatchManifest(request.Arguments);
                foreach (var item in manifest.Items) {
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                    File.Copy(item.SourceWav, item.TargetWav, overwrite: true);
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                }
                return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
            }
        }

        sealed class CancelableProcessRunner : IExternalProcessRunner {
            public bool StartedPendingItem { get; private set; }

            public async Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var manifest = LoadBatchManifest(request.Arguments);
                if (manifest.Items.Count == 0) {
                    return new ProcessExecutionResult { ExitCode = 0 };
                }
                for (var i = 0; i < manifest.Items.Count - 1; i++) {
                    var item = manifest.Items[i];
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                    File.Copy(item.SourceWav, item.TargetWav, overwrite: true);
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                }
                var pendingItem = manifest.Items[^1];
                AppendProgressEvent(manifest.ProgressJsonlPath, "started", pendingItem.RelativePath);
                StartedPendingItem = true;
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new ProcessExecutionResult { ExitCode = 0 };
            }
        }

        sealed class StubRuntimeResolver : IRvcRuntimeResolver {
            readonly RvcRuntimeInfo runtimeInfo;

            public StubRuntimeResolver(string tempRoot) {
                runtimeInfo = new RvcRuntimeInfo {
                    VendorSource = tempRoot,
                    PythonExePath = "python.exe",
                    HubertPath = Path.Combine(tempRoot, "hubert_base.pt"),
                    RmvpePath = Path.Combine(tempRoot, "rmvpe.pt"),
                    WeightRoot = Path.Combine(tempRoot, "weights"),
                    IndexRoot = Path.Combine(tempRoot, "logs"),
                    HelperScriptPath = Path.Combine(tempRoot, "run-rvc-infer.py"),
                    BatchHelperScriptPath = Path.Combine(tempRoot, "run-rvc-batch-infer.py"),
                    ScratchRoot = Path.Combine(tempRoot, "scratch"),
                };
            }

            public IReadOnlyList<RvcModelInfo> ListModels() => Array.Empty<RvcModelInfo>();
            public string? ResolveModelPath(string? value) => value;
            public string? TryResolveModelDisplayName(string? value) => value == null ? null : Path.GetFileNameWithoutExtension(value);
            public string? TryResolveWeightsDirectory() => runtimeInfo.WeightRoot;
            public string? TryResolveModelIndex(string modelPath) => null;
            public RvcRuntimeInfo ResolveRuntime() => runtimeInfo;
            public IReadOnlyList<string> GetRootCandidates() => Array.Empty<string>();
        }

        sealed class StubFfmpegLocator : IFfmpegLocator {
            readonly string? path;

            public StubFfmpegLocator(string? path) {
                this.path = path;
            }

            public string? TryResolve() => path;
        }

        sealed class StubSingerSetupPaths : ISingerSetupPaths {
            readonly string bundledSingerRoot;

            public StubSingerSetupPaths(string setupDataRoot, string installedSingerRoot, string bundledSingerRoot = "") {
                SetupDataRoot = setupDataRoot;
                InstalledSingerRoot = installedSingerRoot;
                this.bundledSingerRoot = bundledSingerRoot;
            }

            public string SetupDataRoot { get; }
            public string InstalledSingerRoot { get; }

            public string GetBundledSingerPath(string singerId) => bundledSingerRoot;
        }

        sealed class BatchRequestManifest {
            [JsonPropertyName("progress_jsonl_path")]
            public string ProgressJsonlPath { get; set; } = string.Empty;

            [JsonPropertyName("items")]
            public List<BatchRequestItem> Items { get; set; } = new();
        }

        sealed class BatchRequestItem {
            [JsonPropertyName("relative_path")]
            public string RelativePath { get; set; } = string.Empty;

            [JsonPropertyName("source_wav")]
            public string SourceWav { get; set; } = string.Empty;

            [JsonPropertyName("target_wav")]
            public string TargetWav { get; set; } = string.Empty;
        }
    }
}
