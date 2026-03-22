using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.SingerSetup {
    public interface IPersonalSingerTrainingService {
        PersonalSingerTrainingStageResult PrepareTrainingWorkspace(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false);

        Task<PersonalSingerTrainingStageResult> TrainModelAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null);
    }

    public sealed class PersonalSingerTrainingService : IPersonalSingerTrainingService {
        readonly SingerSetupSessionStore sessionStore;
        readonly IRvcTrainingRuntimeResolver runtimeResolver;
        readonly IRvcTrainingBackendProbe backendProbe;
        readonly ITrainingBackendPolicy trainingBackendPolicy;
        readonly IExternalProcessRunner processRunner;

        public PersonalSingerTrainingService(
            SingerSetupSessionStore? sessionStore = null,
            IRvcTrainingRuntimeResolver? runtimeResolver = null,
            IRvcTrainingBackendProbe? backendProbe = null,
            ITrainingBackendPolicy? trainingBackendPolicy = null,
            IExternalProcessRunner? processRunner = null) {
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.runtimeResolver = runtimeResolver ?? new RvcTrainingRuntimeResolver();
            this.backendProbe = backendProbe ?? new RvcTrainingBackendProbe();
            this.trainingBackendPolicy = trainingBackendPolicy ?? new DefaultTrainingBackendPolicy();
            this.processRunner = processRunner ?? new SystemExternalProcessRunner();
        }

        public PersonalSingerTrainingStageResult PrepareTrainingWorkspace(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false) {
            options ??= new PersonalSingerTrainingOptions();
            return RunSyncStage(session, () => {
                var runtime = runtimeResolver.ResolveRuntime();
                var plan = GetOrCreatePlan(session, runtime, options, force);
                Directory.CreateDirectory(plan.ExperimentDirectory);
                Directory.CreateDirectory(plan.WeightRoot);
                Directory.CreateDirectory(Path.GetDirectoryName(plan.ConfigPath)!);
                File.Copy(plan.ConfigTemplatePath, plan.ConfigPath, overwrite: true);
                SavePlan(plan);

                session.TrainingExperimentName = plan.ExperimentName;
                session.TrainingExperimentPath = plan.ExperimentDirectory;
                session.TrainingPlanPath = plan.PlanPath;
                session.TrainingConfigPath = plan.ConfigPath;
                session.LastError = string.Empty;
                session.MarkCheckpoint(
                    SingerSetupCheckpointNames.TrainingWorkspacePrepared,
                    new Dictionary<string, string> {
                        ["experiment_name"] = plan.ExperimentName,
                        ["experiment_path"] = plan.ExperimentDirectory,
                        ["config_path"] = plan.ConfigPath,
                        ["sample_rate"] = options.SampleRateTag,
                        ["model_version"] = options.VersionTag,
                    });
                sessionStore.Save(session);
                return new PersonalSingerTrainingStageResult {
                    Session = session,
                    Plan = plan,
                };
            });
        }

        public async Task<PersonalSingerTrainingStageResult> RunPreprocessAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            options ??= new PersonalSingerTrainingOptions();
            var runtime = runtimeResolver.ResolveRuntime();
            var prepared = PrepareTrainingWorkspace(session, options, force);
            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPreprocessed) &&
                Directory.Exists(prepared.Plan.GroundTruthWavsDirectory) &&
                Directory.EnumerateFiles(prepared.Plan.GroundTruthWavsDirectory, "*.wav", SearchOption.TopDirectoryOnly).Any()) {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.DatasetPreprocessed,
                    Message = "Reusing the saved training clips from your last setup run.",
                });
                return prepared;
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupCheckpointNames.DatasetPreprocessed,
                Message = "Preparing your voice clips for training on this computer.",
            });

            var result = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = runtime.PythonExePath,
                WorkingDirectory = runtime.VendorSource,
                Arguments = new[] {
                    runtime.PreprocessScriptPath,
                    prepared.Plan.DatasetPath,
                    SampleRateValue(options.SampleRate).ToString(),
                    Math.Max(1, options.WorkerCount).ToString(),
                    prepared.Plan.ExperimentDirectory,
                    options.DisableParallelPreprocess ? "True" : "False",
                },
                CaptureOutput = true,
            }, cancellationToken);
            EnsureProcessSucceeded("audio preprocessing", result);

            var processedCount = Directory.Exists(prepared.Plan.GroundTruthWavsDirectory)
                ? Directory.EnumerateFiles(prepared.Plan.GroundTruthWavsDirectory, "*.wav", SearchOption.TopDirectoryOnly).Count()
                : 0;
            if (processedCount == 0) {
                throw SaveAndWrapPreprocessFailure(
                    session,
                    prepared.Plan,
                    "Voice training preprocessing finished, but no training clips were created.");
            }

            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.DatasetPreprocessed,
                new Dictionary<string, string> {
                    ["clip_count"] = processedCount.ToString(),
                    ["experiment_path"] = prepared.Plan.ExperimentDirectory,
                });
            sessionStore.Save(session);
            return prepared;
        }

        public async Task<PersonalSingerTrainingStageResult> RunPitchExtractionAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            options ??= new PersonalSingerTrainingOptions();
            var runtime = runtimeResolver.ResolveRuntime();
            var prepared = await RunPreprocessAsync(session, options, force, cancellationToken, progress);
            if (!options.UsePitch) {
                session.LastError = string.Empty;
                session.MarkCheckpoint(
                    SingerSetupCheckpointNames.PitchExtracted,
                    new Dictionary<string, string> {
                        ["skipped"] = "true",
                    });
                sessionStore.Save(session);
                return prepared;
            }
            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.PitchExtracted) &&
                Directory.Exists(prepared.Plan.F0Directory) &&
                Directory.EnumerateFiles(prepared.Plan.F0Directory, "*.npy", SearchOption.TopDirectoryOnly).Any()) {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.PitchExtracted,
                    Message = "Reusing the saved pitch guidance from your last setup run.",
                });
                return prepared;
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupCheckpointNames.PitchExtracted,
                Message = "Analyzing pitch guidance for your singer profile.",
            });

            var arguments = new List<string> {
                runtime.ExtractF0ScriptPath,
                prepared.Plan.ExperimentDirectory,
                Math.Max(1, options.WorkerCount).ToString(),
                options.F0Method,
            };
            if (options.CrepeHopLength.HasValue) {
                arguments.Add(options.CrepeHopLength.Value.ToString());
            }
            var result = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = runtime.PythonExePath,
                WorkingDirectory = runtime.VendorSource,
                Arguments = arguments,
                CaptureOutput = true,
            }, cancellationToken);
            EnsureProcessSucceeded("pitch extraction", result);

            var f0Count = Directory.Exists(prepared.Plan.F0Directory)
                ? Directory.EnumerateFiles(prepared.Plan.F0Directory, "*.npy", SearchOption.TopDirectoryOnly).Count()
                : 0;
            if (f0Count == 0) {
                throw new InvalidOperationException("Voice training pitch extraction finished, but no pitch files were created.");
            }

            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.PitchExtracted,
                new Dictionary<string, string> {
                    ["f0_count"] = f0Count.ToString(),
                    ["method"] = options.F0Method,
                });
            sessionStore.Save(session);
            return prepared;
        }

        public async Task<PersonalSingerTrainingStageResult> RunFeatureExtractionAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            options ??= new PersonalSingerTrainingOptions();
            var runtime = runtimeResolver.ResolveRuntime();
            var prepared = options.UsePitch
                ? await RunPitchExtractionAsync(session, options, force, cancellationToken, progress)
                : await RunPreprocessAsync(session, options, force, cancellationToken, progress);
            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.FeaturesExtracted) &&
                Directory.Exists(prepared.Plan.FeatureDirectory) &&
                Directory.EnumerateFiles(prepared.Plan.FeatureDirectory, "*.npy", SearchOption.TopDirectoryOnly).Any()) {
                ValidateFeatureOutputs(session, prepared.Plan);
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.FeaturesExtracted,
                    Message = "Reusing the saved voice features from your last setup run.",
                });
                return prepared;
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupCheckpointNames.FeaturesExtracted,
                Message = "Extracting voice features for your model.",
            });

            var result = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = runtime.PythonExePath,
                WorkingDirectory = runtime.VendorSource,
                Arguments = new[] {
                    runtime.ExtractFeatureScriptPath,
                    "auto",
                    "1",
                    "0",
                    prepared.Plan.ExperimentDirectory,
                    options.VersionTag,
                },
                CaptureOutput = true,
            }, cancellationToken);
            EnsureProcessSucceeded("feature extraction", result);

            var featureCount = Directory.Exists(prepared.Plan.FeatureDirectory)
                ? Directory.EnumerateFiles(prepared.Plan.FeatureDirectory, "*.npy", SearchOption.TopDirectoryOnly).Count()
                : 0;
            ValidateFeatureOutputs(session, prepared.Plan, featureCount);

            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.FeaturesExtracted,
                new Dictionary<string, string> {
                    ["feature_count"] = featureCount.ToString(),
                    ["feature_dim"] = options.FeatureDimension.ToString(),
                    ["expected_clip_count"] = CountTrainingClips(prepared.Plan).ToString(),
                });
            sessionStore.Save(session);
            return prepared;
        }

        public async Task<PersonalSingerTrainingStageResult> CreateTrainingFileListAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            options ??= new PersonalSingerTrainingOptions();
            var prepared = await RunFeatureExtractionAsync(session, options, force, cancellationToken, progress);
            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.TrainingFileListCreated) &&
                File.Exists(prepared.Plan.FileListPath)) {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.TrainingFileListCreated,
                    Message = "Reusing the saved training plan from your last setup run.",
                });
                return prepared;
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupCheckpointNames.TrainingFileListCreated,
                Message = "Organizing the training plan for your singer profile.",
            });

            var lines = BuildFileList(prepared.Plan, options);
            ValidateTrainingFileList(session, prepared.Plan, lines);
            File.WriteAllLines(prepared.Plan.FileListPath, lines);

            session.TrainingFileListPath = prepared.Plan.FileListPath;
            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.TrainingFileListCreated,
                new Dictionary<string, string> {
                    ["filelist_path"] = prepared.Plan.FileListPath,
                    ["entry_count"] = lines.Count.ToString(),
                });
            sessionStore.Save(session);
            return prepared;
        }

        public async Task<PersonalSingerTrainingStageResult> TrainModelAsync(
            SingerSetupSession session,
            PersonalSingerTrainingOptions? options = null,
            bool force = false,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            options ??= new PersonalSingerTrainingOptions();
            var runtime = runtimeResolver.ResolveRuntime();
            var prepared = await CreateTrainingFileListAsync(session, options, force, cancellationToken, progress);
            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained) &&
                !string.IsNullOrWhiteSpace(session.TrainedModelPath) &&
                File.Exists(session.TrainedModelPath)) {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.ModelTrained,
                    Message = "Reusing the saved personal singer profile from your last setup run.",
                });
                return prepared;
            }

            var backend = await backendProbe.ProbeAsync(runtime, cancellationToken);
            if (!trainingBackendPolicy.IsSatisfied(backend)) {
                throw new InvalidOperationException(trainingBackendPolicy.BuildUnavailableSummary());
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupCheckpointNames.ModelTrained,
                Message = "Training your personal singer profile. This can take a while and depends on your computer.",
            });

            DeleteTrainingResumeArtifacts(prepared.Plan);
            var arguments = BuildTrainingArguments(runtime, prepared.Plan, options, backend);
            var result = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = runtime.PythonExePath,
                WorkingDirectory = runtime.VendorSource,
                Arguments = arguments,
                CaptureOutput = true,
            }, cancellationToken);
            if (result.TimedOut || result.ExitCode != 0) {
                throw SaveAndWrapModelTrainingFailure(
                    session,
                    prepared.Plan,
                    BuildProcessFailureDetails(result, "Voice training model training failed."),
                    result.TimedOut ? new TimeoutException("Voice training model training timed out.") : null);
            }

            var modelPath = options.SaveEveryWeights && File.Exists(prepared.Plan.ExpectedModelPath)
                ? prepared.Plan.ExpectedModelPath
                : string.Empty;
            if (string.IsNullOrWhiteSpace(modelPath)) {
                throw SaveAndWrapModelTrainingFailure(
                    session,
                    prepared.Plan,
                    "Voice training finished, but the usable model file was not found in the weights folder.");
            }

            session.TrainedModelPath = modelPath;
            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.ModelTrained,
                new Dictionary<string, string> {
                    ["model_path"] = modelPath,
                    ["backend"] = backend.Summary,
                });
            sessionStore.Save(session);
            return prepared;
        }

        PersonalSingerTrainingStageResult RunSyncStage(
            SingerSetupSession session,
            Func<PersonalSingerTrainingStageResult> action) {
            try {
                return action();
            } catch (Exception ex) {
                session.LastError = ex.Message;
                sessionStore.Save(session);
                throw;
            }
        }

        SingerSetupUserFacingException SaveAndWrapPreprocessFailure(
            SingerSetupSession session,
            PersonalSingerTrainingPlan plan,
            string fallbackDetails,
            Exception? innerException = null) {
            var technicalDetails = ReadPreprocessFailureDetails(plan) ?? fallbackDetails;
            session.LastError = technicalDetails;
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I hit a snag while preparing your Stage 1 training clips",
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see the runtime error.",
                technicalDetails,
                innerException);
        }

        SingerSetupUserFacingException SaveAndWrapModelTrainingFailure(
            SingerSetupSession session,
            PersonalSingerTrainingPlan plan,
            string technicalDetails,
            Exception? innerException = null) {
            session.LastError = technicalDetails;
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I hit a snag while training your Stage 1 voice model",
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see the training error.",
                technicalDetails,
                innerException);
        }

        SingerSetupUserFacingException SaveAndWrapFeaturePreparationFailure(
            SingerSetupSession session,
            string technicalDetails,
            Exception? innerException = null) {
            session.LastError = technicalDetails;
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I hit a snag while preparing your Stage 1 voice model",
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see what went wrong.",
                technicalDetails,
                innerException);
        }

        PersonalSingerTrainingPlan GetOrCreatePlan(
            SingerSetupSession session,
            RvcTrainingRuntimeInfo runtime,
            PersonalSingerTrainingOptions options,
            bool force) {
            ValidateSessionForTraining(session);
            if (!force &&
                !string.IsNullOrWhiteSpace(session.TrainingPlanPath) &&
                File.Exists(session.TrainingPlanPath)) {
                var saved = JsonConvert.DeserializeObject<PersonalSingerTrainingPlan>(File.ReadAllText(session.TrainingPlanPath));
                if (saved != null) {
                    return saved;
                }
            }

            var logRoot = string.IsNullOrWhiteSpace(runtime.LogRoot)
                ? Path.Combine(runtime.VendorSource, "logs")
                : runtime.LogRoot;
            var weightRoot = string.IsNullOrWhiteSpace(runtime.WeightRoot)
                ? Path.Combine(runtime.VendorSource, "weights")
                : runtime.WeightRoot;
            Directory.CreateDirectory(logRoot);
            Directory.CreateDirectory(weightRoot);

            var experimentName = SanitizeExperimentName(session.SingerName, session.SessionId);
            var experimentDirectory = Path.Combine(logRoot, experimentName);
            var trainingRoot = Path.Combine(session.WorkingDirectory, "Training");
            Directory.CreateDirectory(trainingRoot);
            return new PersonalSingerTrainingPlan {
                SessionId = session.SessionId,
                SingerName = session.SingerName,
                Options = options,
                RuntimeRoot = runtime.VendorSource,
                PythonExePath = runtime.PythonExePath,
                ExperimentName = experimentName,
                ExperimentDirectory = experimentDirectory,
                DatasetPath = session.PreparedDatasetPath,
                ConfigTemplatePath = ResolveConfigTemplatePath(runtime, options),
                ConfigPath = Path.Combine(experimentDirectory, "config.json"),
                GroundTruthWavsDirectory = Path.Combine(experimentDirectory, "0_gt_wavs"),
                Mono16kDirectory = Path.Combine(experimentDirectory, "1_16k_wavs"),
                F0Directory = Path.Combine(experimentDirectory, "2a_f0"),
                F0NsfDirectory = Path.Combine(experimentDirectory, "2b-f0nsf"),
                FeatureDirectory = Path.Combine(experimentDirectory, options.FeatureDimension == 256 ? "3_feature256" : "3_feature768"),
                FileListPath = Path.Combine(experimentDirectory, "filelist.txt"),
                WeightRoot = weightRoot,
                ExpectedModelPath = Path.Combine(weightRoot, $"{experimentName}.pth"),
                MuteRoot = runtime.MuteRoot,
                PlanPath = Path.Combine(trainingRoot, "training-plan.json"),
            };
        }

        static void ValidateSessionForTraining(SingerSetupSession session) {
            if (session == null) {
                throw new ArgumentNullException(nameof(session));
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared) ||
                string.IsNullOrWhiteSpace(session.PreparedDatasetPath) ||
                !Directory.Exists(session.PreparedDatasetPath)) {
                throw new InvalidOperationException("A prepared training dataset is required before voice training can begin.");
            }
            if (string.IsNullOrWhiteSpace(session.WorkingDirectory) || !Directory.Exists(session.WorkingDirectory)) {
                throw new InvalidOperationException("The singer setup session is missing a working directory.");
            }
        }

        static int SampleRateValue(PersonalSingerTrainingSampleRate value) {
            return value switch {
                PersonalSingerTrainingSampleRate.Khz32 => 32000,
                PersonalSingerTrainingSampleRate.Khz48 => 48000,
                _ => 40000,
            };
        }

        static string ResolveConfigTemplatePath(RvcTrainingRuntimeInfo runtime, PersonalSingerTrainingOptions options) {
            var fileName = options.SampleRate switch {
                PersonalSingerTrainingSampleRate.Khz32 => options.ModelVersion == PersonalSingerTrainingModelVersion.V1 ? "32k.json" : "32k_v2.json",
                PersonalSingerTrainingSampleRate.Khz48 => options.ModelVersion == PersonalSingerTrainingModelVersion.V1 ? "48k.json" : "48k_v2.json",
                _ => "40k.json",
            };
            var path = Path.Combine(runtime.ConfigRoot, fileName);
            if (!File.Exists(path)) {
                throw new FileNotFoundException("The required voice training config template was not found.", path);
            }
            return path;
        }

        static void SavePlan(PersonalSingerTrainingPlan plan) {
            Directory.CreateDirectory(Path.GetDirectoryName(plan.PlanPath)!);
            File.WriteAllText(plan.PlanPath, JsonConvert.SerializeObject(plan, Formatting.Indented));
        }

        static string SanitizeExperimentName(string singerName, string sessionId) {
            var invalid = Path.GetInvalidFileNameChars().ToHashSet();
            var cleaned = new string((singerName ?? string.Empty)
                .Trim()
                .Select(ch => invalid.Contains(ch) ? '-' : char.IsWhiteSpace(ch) ? '-' : ch)
                .ToArray())
                .Trim('-');
            if (string.IsNullOrWhiteSpace(cleaned)) {
                cleaned = "personal-singer";
            }
            return $"{cleaned.ToLowerInvariant()}-{sessionId[..8]}";
        }

        static string? ReadPreprocessFailureDetails(PersonalSingerTrainingPlan plan) {
            var logPath = Path.Combine(plan.ExperimentDirectory, "preprocess.log");
            if (!File.Exists(logPath)) {
                return null;
            }

            var lines = File.ReadAllLines(logPath)
                .Select(line => line.Trim())
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToArray();
            if (lines.Length == 0) {
                return null;
            }

            var tail = lines.Skip(System.Math.Max(0, lines.Length - 12));
            return string.Join(System.Environment.NewLine, tail);
        }

        static string BuildProcessFailureDetails(ProcessExecutionResult result, string fallback) {
            var details = TailNonEmptyLines(result.StandardError, maxLines: 20);
            if (!string.IsNullOrWhiteSpace(details)) {
                return details;
            }
            details = TailNonEmptyLines(result.StandardOutput, maxLines: 20);
            if (!string.IsNullOrWhiteSpace(details)) {
                return details;
            }
            return fallback;
        }

        static string TailNonEmptyLines(string value, int maxLines) {
            if (string.IsNullOrWhiteSpace(value)) {
                return string.Empty;
            }
            var lines = value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.TrimEnd())
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToArray();
            if (lines.Length == 0) {
                return string.Empty;
            }
            return string.Join(System.Environment.NewLine, lines.Skip(System.Math.Max(0, lines.Length - maxLines)));
        }

        static void EnsureProcessSucceeded(string stageName, ProcessExecutionResult result) {
            if (result.TimedOut) {
                throw new TimeoutException($"Voice training {stageName} timed out.");
            }
            if (result.ExitCode != 0) {
                throw new InvalidOperationException($"Voice training {stageName} failed: {FirstUsefulLine(result.StandardError, result.StandardOutput)}");
            }
        }

        static string FirstUsefulLine(params string[] values) {
            foreach (var value in values.Where(value => !string.IsNullOrWhiteSpace(value))) {
                var line = value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => part.Trim())
                    .FirstOrDefault(part => !string.IsNullOrWhiteSpace(part));
                if (!string.IsNullOrWhiteSpace(line)) {
                    return line;
                }
            }
            return "Unknown runtime error.";
        }

        void ValidateFeatureOutputs(
            SingerSetupSession session,
            PersonalSingerTrainingPlan plan,
            int? featureCountOverride = null) {
            var clipCount = CountTrainingClips(plan);
            var featureCount = featureCountOverride ?? CountTopLevelFiles(plan.FeatureDirectory, "*.npy");
            if (featureCount <= 0) {
                throw SaveAndWrapFeaturePreparationFailure(
                    session,
                    "Voice training feature extraction finished, but no usable feature files were created.");
            }
            if (clipCount > 0 && featureCount < clipCount) {
                throw SaveAndWrapFeaturePreparationFailure(
                    session,
                    $"Voice training feature extraction only produced {featureCount} usable feature file(s) for {clipCount} prepared clip(s).");
            }
        }

        void ValidateTrainingFileList(
            SingerSetupSession session,
            PersonalSingerTrainingPlan plan,
            IReadOnlyList<string> lines) {
            var clipCount = CountTrainingClips(plan);
            var trainingEntryCount = Math.Max(0, lines.Count - 2);
            if (clipCount > 0 && trainingEntryCount < clipCount) {
                throw SaveAndWrapFeaturePreparationFailure(
                    session,
                    $"Voice training only produced {trainingEntryCount} usable training entry file(s) for {clipCount} prepared clip(s).");
            }
        }

        static int CountTrainingClips(PersonalSingerTrainingPlan plan) {
            return CountTopLevelFiles(plan.GroundTruthWavsDirectory, "*.wav");
        }

        static int CountTopLevelFiles(string directory, string pattern) {
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Count()
                : 0;
        }

        static void DeleteTrainingResumeArtifacts(PersonalSingerTrainingPlan plan) {
            DeleteMatchingFiles(plan.ExperimentDirectory, "G_*.pth");
            DeleteMatchingFiles(plan.ExperimentDirectory, "D_*.pth");
            DeleteMatchingFiles(plan.WeightRoot, $"{plan.ExperimentName}*.pth");
        }

        static void DeleteMatchingFiles(string directory, string pattern) {
            if (!Directory.Exists(directory)) {
                return;
            }
            foreach (var path in Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly)) {
                File.Delete(path);
            }
        }

        static List<string> BuildTrainingArguments(
            RvcTrainingRuntimeInfo runtime,
            PersonalSingerTrainingPlan plan,
            PersonalSingerTrainingOptions options,
            RvcTrainingBackendAvailability backend) {
            var arguments = new List<string> {
                runtime.TrainScriptPath,
                "-e", plan.ExperimentName,
                "-sr", options.SampleRateTag,
                "-f0", options.UsePitch ? "1" : "0",
                "-bs", options.BatchSize.ToString(),
                "-te", options.TotalEpochs.ToString(),
                "-se", options.SaveEveryEpoch.ToString(),
                "-l", options.KeepLatestCheckpointOnly ? "1" : "0",
                "-c", options.CacheDatasetInGpu ? "1" : "0",
                "-sw", options.SaveEveryWeights ? "1" : "0",
                "-v", options.VersionTag,
                "-li", options.LogInterval.ToString(),
            };
            if (backend.HasCuda) {
                arguments.Add("-g");
                arguments.Add(string.IsNullOrWhiteSpace(options.PreferredGpuIds) ? "0" : options.PreferredGpuIds!);
            }
            AddOptionalPath(arguments, "-pg", options.GeneratorPretrainPath);
            AddOptionalPath(arguments, "-pd", options.DiscriminatorPretrainPath);
            return arguments;
        }

        static void AddOptionalPath(List<string> arguments, string flag, string? path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            if (!File.Exists(path)) {
                throw new FileNotFoundException("A configured voice training weight file was not found.", path);
            }
            arguments.Add(flag);
            arguments.Add(path);
        }

        static IReadOnlyList<string> BuildFileList(PersonalSingerTrainingPlan plan, PersonalSingerTrainingOptions options) {
            var names = GetCommonTrainingNames(plan, options.UsePitch);
            if (names.Count == 0) {
                throw new InvalidOperationException("Voice training outputs are incomplete, so the training file list could not be created.");
            }
            var lines = names
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Select(name => BuildTrainingEntry(plan, options, name))
                .ToList();
            lines.Add(BuildMuteEntry(plan, options));
            lines.Add(BuildMuteEntry(plan, options));
            return lines;
        }

        static IReadOnlyCollection<string> GetCommonTrainingNames(PersonalSingerTrainingPlan plan, bool usePitch) {
            var names = new HashSet<string>(EnumerateBaseNames(plan.GroundTruthWavsDirectory, "*.wav"), StringComparer.OrdinalIgnoreCase);
            names.IntersectWith(EnumerateBaseNames(plan.FeatureDirectory, "*.npy"));
            if (usePitch) {
                names.IntersectWith(EnumerateBaseNames(plan.F0Directory, "*.npy"));
                names.IntersectWith(EnumerateBaseNames(plan.F0NsfDirectory, "*.npy"));
            }
            return names;
        }

        static IEnumerable<string> EnumerateBaseNames(string directory, string pattern) {
            if (!Directory.Exists(directory)) {
                return Array.Empty<string>();
            }
            return Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly)
                .Select(path => StripAllExtensions(Path.GetFileName(path)))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        static string BuildTrainingEntry(PersonalSingerTrainingPlan plan, PersonalSingerTrainingOptions options, string name) {
            var wavPath = EscapePath(Path.Combine(plan.GroundTruthWavsDirectory, $"{name}.wav"));
            var featurePath = EscapePath(Path.Combine(plan.FeatureDirectory, $"{name}.npy"));
            if (!options.UsePitch) {
                return $"{wavPath}|{featurePath}|0";
            }
            var f0Path = EscapePath(Path.Combine(plan.F0Directory, $"{name}.wav.npy"));
            var f0NsfPath = EscapePath(Path.Combine(plan.F0NsfDirectory, $"{name}.wav.npy"));
            return $"{wavPath}|{featurePath}|{f0Path}|{f0NsfPath}|0";
        }

        static string BuildMuteEntry(PersonalSingerTrainingPlan plan, PersonalSingerTrainingOptions options) {
            var muteWav = Path.Combine(plan.MuteRoot, "0_gt_wavs", $"mute{options.SampleRateTag}.wav");
            var muteFeature = Path.Combine(plan.MuteRoot, $"3_feature{options.FeatureDimension}", "mute.npy");
            if (!File.Exists(muteWav) || !File.Exists(muteFeature)) {
                throw new FileNotFoundException("The packaged mute assets required for training were not found.");
            }
            if (!options.UsePitch) {
                return $"{EscapePath(muteWav)}|{EscapePath(muteFeature)}|0";
            }
            var muteF0 = Path.Combine(plan.MuteRoot, "2a_f0", "mute.wav.npy");
            var muteF0Nsf = Path.Combine(plan.MuteRoot, "2b-f0nsf", "mute.wav.npy");
            if (!File.Exists(muteF0) || !File.Exists(muteF0Nsf)) {
                throw new FileNotFoundException("The packaged mute pitch assets required for training were not found.");
            }
            return $"{EscapePath(muteWav)}|{EscapePath(muteFeature)}|{EscapePath(muteF0)}|{EscapePath(muteF0Nsf)}|0";
        }

        static string EscapePath(string path) => path.Replace("\\", "\\\\");

        static string StripAllExtensions(string fileName) {
            var current = fileName;
            while (!string.IsNullOrWhiteSpace(Path.GetExtension(current))) {
                current = Path.GetFileNameWithoutExtension(current);
            }
            return current;
        }
    }
}
