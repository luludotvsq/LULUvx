#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerSetupOrchestratorTest : IDisposable {
        readonly string tempRoot;
        readonly SingerSetupSessionStore sessionStore;
        readonly PersonalSingerSetupService setupService;

        public PersonalSingerSetupOrchestratorTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-setup-orchestrator-test-" + Guid.NewGuid().ToString("N"));
            sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "sessions"));
            setupService = new PersonalSingerSetupService(sessionStore);
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public async Task ContinueAsyncRunsDatasetStepWhenDatasetIsNext() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SourcePath = Path.Combine(tempRoot, "voice.wav");
            session.SingerName = "Test Singer";
            File.WriteAllText(session.SourcePath, "wav");
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            sessionStore.Save(session);

            var datasetService = new FakeDatasetPreparationService(sessionStore);
            var orchestrator = CreateOrchestrator(datasetService: datasetService);

            var result = await orchestrator.ContinueAsync(session.SessionId);

            Assert.Equal(PersonalSingerWorkflowStep.PrepareDataset, result.ExecutedStep);
            Assert.Equal(1, datasetService.CallCount);
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared));
        }

        [Fact]
        public async Task ContinueAsyncRunsTrainingStepWhenModelIsNext() {
            var session = CreateTrainingReadySession();
            var trainingService = new FakeTrainingService(sessionStore);
            var orchestrator = CreateOrchestrator(trainingService: trainingService);

            var result = await orchestrator.ContinueAsync(session.SessionId);

            Assert.Equal(PersonalSingerWorkflowStep.TrainVoiceModel, result.ExecutedStep);
            Assert.Equal(1, trainingService.TrainCallCount);
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained));
        }

        [Fact]
        public async Task ContinueAsyncRunsBuildStepAndReturnsInstallPath() {
            var session = CreateTrainedSession();
            var packageService = new FakePackageBuildService(sessionStore, Path.Combine(tempRoot, "InstalledSinger"));
            var orchestrator = CreateOrchestrator(packageService: packageService);

            var result = await orchestrator.ContinueAsync(session.SessionId);

            Assert.Equal(PersonalSingerWorkflowStep.BuildSingerPackage, result.ExecutedStep);
            Assert.True(result.SingerInstalled);
            Assert.Equal(packageService.InstallPath, result.InstalledSingerPath);
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered));
        }

        [Fact]
        public async Task ContinueStage1AsyncRunsThroughInternalCheckpointAndDemo() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = "Stage 1 Singer";
            session.SourcePath = Path.Combine(tempRoot, "voice.wav");
            File.WriteAllText(session.SourcePath, "wav");
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            sessionStore.Save(session);
            var datasetService = new FakeDatasetPreparationService(sessionStore);
            var trainingService = new FakeTrainingService(sessionStore);
            var demoService = new FakeStage1DemoService(sessionStore);
            var orchestrator = CreateOrchestrator(
                datasetService: datasetService,
                trainingService: trainingService,
                stage1DemoService: demoService);

            var result = await orchestrator.ContinueStage1Async(
                session.SessionId,
                new PersonalSingerStage1DemoRequest {
                    SessionId = session.SessionId,
                    ModelPath = Path.Combine(tempRoot, "model.pth"),
                    AcapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav"),
                    InstrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav"),
                });

            Assert.True(result.Stage1Completed);
            Assert.Equal(
                new[] {
                    PersonalSingerWorkflowStep.PrepareDataset,
                    PersonalSingerWorkflowStep.PrepareTrainingWorkspace,
                    PersonalSingerWorkflowStep.TrainVoiceModel,
                    PersonalSingerWorkflowStep.GenerateStage1Demo,
                },
                result.ExecutedSteps);
            Assert.Equal(1, demoService.CallCount);
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.DemoMixCreated));
        }

        [Fact]
        public async Task ContinueStage1AsyncAutoProvisionsBundledRuntimeBeforeTraining() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = "Stage 1 Singer";
            session.SourcePath = Path.Combine(tempRoot, "voice.wav");
            File.WriteAllText(session.SourcePath, "wav");
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            sessionStore.Save(session);
            var provisioningService = new StubRuntimeProvisioningService(canProvisionFromBundle: true);
            var statusService = new StubRuntimeStatusService(provisioningService);
            var progressUpdates = new List<SingerSetupProgressInfo>();
            var orchestrator = CreateOrchestrator(
                runtimeStatusService: statusService,
                runtimeProvisioningService: provisioningService);

            var result = await orchestrator.ContinueStage1Async(
                session.SessionId,
                new PersonalSingerStage1DemoRequest {
                    SessionId = session.SessionId,
                    ModelPath = Path.Combine(tempRoot, "model.pth"),
                    AcapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav"),
                    InstrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav"),
                },
                progress: new Progress<SingerSetupProgressInfo>(progressUpdates.Add));

            Assert.True(result.Stage1Completed);
            Assert.Equal(1, provisioningService.EnsureCallCount);
            Assert.Contains(
                progressUpdates,
                update => update.StageKey == SingerSetupProgressStageNames.RuntimeProvisioning);
        }

        [Fact]
        public async Task ContinueAsyncAutoProvisionsBundledRuntimeBeforePackageBuild() {
            var session = CreateTrainedSession();
            var provisioningService = new StubRuntimeProvisioningService(canProvisionFromBundle: true);
            var statusService = new StubRuntimeStatusService(provisioningService);
            var progressUpdates = new List<SingerSetupProgressInfo>();
            var orchestrator = CreateOrchestrator(
                runtimeStatusService: statusService,
                runtimeProvisioningService: provisioningService);

            var result = await orchestrator.ContinueAsync(
                session.SessionId,
                progress: new Progress<SingerSetupProgressInfo>(progressUpdates.Add));

            Assert.Equal(PersonalSingerWorkflowStep.BuildSingerPackage, result.ExecutedStep);
            Assert.True(result.SingerInstalled);
            Assert.Equal(1, provisioningService.EnsureCallCount);
            Assert.Contains(
                progressUpdates,
                update => update.StageKey == SingerSetupProgressStageNames.RuntimeProvisioning);
        }

        [Fact]
        public async Task ContinueStage1AsyncSavesTechnicalRuntimeErrorAndThrowsFriendlyFailureWhenNoBundleExists() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = "Stage 1 Singer";
            session.SourcePath = Path.Combine(tempRoot, "voice.wav");
            File.WriteAllText(session.SourcePath, "wav");
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            sessionStore.Save(session);
            var provisioningService = new StubRuntimeProvisioningService(canProvisionFromBundle: false);
            var statusService = new StubRuntimeStatusService(
                provisioningService,
                missingRuntimeMessage: "RVC training runtime root was not found. Install the bundled runtime or set LULUVX_RVC_ROOT.");
            var orchestrator = CreateOrchestrator(
                runtimeStatusService: statusService,
                runtimeProvisioningService: provisioningService);

            var exception = await Assert.ThrowsAsync<SingerSetupUserFacingException>(() => orchestrator.ContinueStage1Async(
                session.SessionId,
                new PersonalSingerStage1DemoRequest {
                    SessionId = session.SessionId,
                    ModelPath = Path.Combine(tempRoot, "model.pth"),
                    AcapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav"),
                    InstrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav"),
                }));

            Assert.Equal("I couldn't get the singer setup tools ready", exception.UserTitle);
            Assert.Equal(
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see what went wrong.",
                exception.UserBody);
            Assert.Equal(
                "RVC training runtime root was not found. Install the bundled runtime or set LULUVX_RVC_ROOT.",
                sessionStore.TryLoad(session.SessionId)?.LastError);
        }

        PersonalSingerSetupOrchestrator CreateOrchestrator(
            IVoiceDatasetPreparationService? datasetService = null,
            IPersonalSingerTrainingService? trainingService = null,
            IPersonalSingerStage1DemoService? stage1DemoService = null,
            IPersonalSingerPackageBuildService? packageService = null,
            ISingerSetupRuntimeStatusService? runtimeStatusService = null,
            ISingerSetupRuntimeProvisioningService? runtimeProvisioningService = null) {
            return new PersonalSingerSetupOrchestrator(
                sessionStore: sessionStore,
                setupService: setupService,
                datasetPreparationService: datasetService ?? new FakeDatasetPreparationService(sessionStore),
                trainingService: trainingService ?? new FakeTrainingService(sessionStore),
                stage1DemoService: stage1DemoService ?? new FakeStage1DemoService(sessionStore),
                packageBuildService: packageService ?? new FakePackageBuildService(sessionStore, Path.Combine(tempRoot, "InstalledSinger")),
                workflowPlanner: new PersonalSingerWorkflowPlanner(),
                runtimeStatusService: runtimeStatusService ?? new StubRuntimeStatusService(new StubRuntimeProvisioningService(canProvisionFromBundle: false, runtimeInstalled: true)),
                runtimeProvisioningService: runtimeProvisioningService ?? new StubRuntimeProvisioningService(canProvisionFromBundle: false, runtimeInstalled: true));
        }

        SingerSetupSession CreateTrainingReadySession() {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = "Test Singer";
            session.PreparedDatasetPath = Path.Combine(tempRoot, "dataset");
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            session.MarkCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
            session.MarkCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared);
            sessionStore.Save(session);
            return session;
        }

        SingerSetupSession CreateTrainedSession() {
            var session = CreateTrainingReadySession();
            session.TrainedModelPath = Path.Combine(tempRoot, "model.pth");
            File.WriteAllText(session.TrainedModelPath, "model");
            session.MarkCheckpoint(SingerSetupCheckpointNames.ModelTrained);
            sessionStore.Save(session);
            return session;
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class FakeDatasetPreparationService : IVoiceDatasetPreparationService {
            readonly SingerSetupSessionStore sessionStore;
            public int CallCount { get; private set; }

            public FakeDatasetPreparationService(SingerSetupSessionStore sessionStore) {
                this.sessionStore = sessionStore;
            }

            public VoiceDatasetPreparationResult Prepare(SingerSetupSession session, bool force = false) {
                CallCount++;
                session.PreparedDatasetPath = Path.Combine(session.WorkingDirectory, "Dataset", "raw");
                session.MarkCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
                sessionStore.Save(session);
                return new VoiceDatasetPreparationResult {
                    Session = session,
                    DatasetPath = session.PreparedDatasetPath,
                    AudioFileCount = 1,
                };
            }
        }

        sealed class FakeTrainingService : IPersonalSingerTrainingService {
            readonly SingerSetupSessionStore sessionStore;
            public int TrainCallCount { get; private set; }

            public FakeTrainingService(SingerSetupSessionStore sessionStore) {
                this.sessionStore = sessionStore;
            }

            public PersonalSingerTrainingStageResult PrepareTrainingWorkspace(
                SingerSetupSession session,
                PersonalSingerTrainingOptions? options = null,
                bool force = false) {
                session.MarkCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared);
                sessionStore.Save(session);
                return new PersonalSingerTrainingStageResult {
                    Session = session,
                    Plan = new PersonalSingerTrainingPlan {
                        ExperimentName = "test",
                        ExperimentDirectory = Path.Combine(session.WorkingDirectory, "exp"),
                        DatasetPath = session.PreparedDatasetPath,
                        WeightRoot = Path.Combine(session.WorkingDirectory, "weights"),
                        ConfigTemplatePath = Path.Combine(session.WorkingDirectory, "config.json"),
                        ConfigPath = Path.Combine(session.WorkingDirectory, "config.runtime.json"),
                        PlanPath = Path.Combine(session.WorkingDirectory, "plan.json"),
                    },
                };
            }

            public Task<PersonalSingerTrainingStageResult> TrainModelAsync(
                SingerSetupSession session,
                PersonalSingerTrainingOptions? options = null,
                bool force = false,
                CancellationToken cancellationToken = default,
                IProgress<SingerSetupProgressInfo>? progress = null) {
                TrainCallCount++;
                session.TrainedModelPath = Path.Combine(session.WorkingDirectory, "weights", "voice.pth");
                Directory.CreateDirectory(Path.GetDirectoryName(session.TrainedModelPath)!);
                File.WriteAllText(session.TrainedModelPath, "model");
                session.MarkCheckpoint(SingerSetupCheckpointNames.ModelTrained);
                sessionStore.Save(session);
                return Task.FromResult(new PersonalSingerTrainingStageResult {
                    Session = session,
                    Plan = new PersonalSingerTrainingPlan {
                        ExperimentName = "test",
                        ExperimentDirectory = Path.Combine(session.WorkingDirectory, "exp"),
                        DatasetPath = session.PreparedDatasetPath,
                        WeightRoot = Path.Combine(session.WorkingDirectory, "weights"),
                        ConfigTemplatePath = Path.Combine(session.WorkingDirectory, "config.json"),
                        ConfigPath = Path.Combine(session.WorkingDirectory, "config.runtime.json"),
                        PlanPath = Path.Combine(session.WorkingDirectory, "plan.json"),
                    },
                });
            }
        }

        sealed class FakePackageBuildService : IPersonalSingerPackageBuildService {
            readonly SingerSetupSessionStore sessionStore;
            public string InstallPath { get; }

            public FakePackageBuildService(SingerSetupSessionStore sessionStore, string installPath) {
                this.sessionStore = sessionStore;
                InstallPath = installPath;
            }

            public Task<PersonalSingerPackageBuildResult> RunAsync(
                PersonalSingerPackageBuildRequest request,
                CancellationToken cancellationToken = default,
                IProgress<SingerSetupProgressInfo>? progress = null) {
                var sessionId = request.SessionId
                    ?? throw new InvalidOperationException();
                var session = sessionStore.TryLoad(sessionId)
                    ?? throw new InvalidOperationException();
                session.MarkCheckpoint(SingerSetupCheckpointNames.FullSingerConverted);
                session.MarkCheckpoint(
                    SingerSetupCheckpointNames.SingerRegistered,
                    new Dictionary<string, string> {
                        ["installed_path"] = InstallPath,
                    });
                sessionStore.Save(session);
                return Task.FromResult(new PersonalSingerPackageBuildResult {
                    Session = session,
                    InstalledSingerPath = InstallPath,
                });
            }
        }

        sealed class FakeStage1DemoService : IPersonalSingerStage1DemoService {
            readonly SingerSetupSessionStore sessionStore;
            public int CallCount { get; private set; }

            public FakeStage1DemoService(SingerSetupSessionStore sessionStore) {
                this.sessionStore = sessionStore;
            }

            public Task<PersonalSingerStage1DemoResult> RunAsync(
                PersonalSingerStage1DemoRequest request,
                CancellationToken cancellationToken = default,
                IProgress<SingerSetupProgressInfo>? progress = null) {
                CallCount++;
                var session = sessionStore.TryLoad(request.SessionId)
                    ?? throw new InvalidOperationException();
                session.GeneratedDemoVocalPath = Path.Combine(session.WorkingDirectory, "Stage1Demo", "demo-vocal.wav");
                session.GeneratedDemoMixPath = Path.Combine(session.WorkingDirectory, "Stage1Demo", "demo.wav");
                Directory.CreateDirectory(Path.GetDirectoryName(session.GeneratedDemoMixPath)!);
                File.WriteAllText(session.GeneratedDemoVocalPath, "vocal");
                File.WriteAllText(session.GeneratedDemoMixPath, "mix");
                session.MarkCheckpoint(SingerSetupCheckpointNames.DemoVocalConverted);
                session.MarkCheckpoint(SingerSetupCheckpointNames.DemoMixCreated);
                session.OnboardingStage = SingerSetupOnboardingStageNames.Stage1Reveal;
                sessionStore.Save(session);
                return Task.FromResult(new PersonalSingerStage1DemoResult {
                    Session = session,
                    DemoVocalPath = session.GeneratedDemoVocalPath,
                    DemoMixPath = session.GeneratedDemoMixPath,
                    ManifestPath = Path.Combine(session.WorkingDirectory, "Stage1Demo", "manifest.json"),
                });
            }
        }

        sealed class StubRuntimeStatusService : ISingerSetupRuntimeStatusService {
            readonly StubRuntimeProvisioningService provisioningService;
            readonly string missingRuntimeMessage;

            public StubRuntimeStatusService(
                StubRuntimeProvisioningService provisioningService,
                string missingRuntimeMessage = "Runtime missing") {
                this.provisioningService = provisioningService;
                this.missingRuntimeMessage = missingRuntimeMessage;
            }

            public Task<SingerSetupRuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default) {
                return Task.FromResult(new SingerSetupRuntimeStatus {
                    RuntimeResolved = provisioningService.RuntimeInstalled,
                    TrainingBackendReady = provisioningService.RuntimeInstalled,
                    CanInstallPackagedRuntime = !provisioningService.RuntimeInstalled && provisioningService.CanProvisionFromBundle,
                    Title = provisioningService.RuntimeInstalled
                        ? "Singer setup tools are ready"
                        : "Singer setup tools need attention",
                    Summary = provisioningService.RuntimeInstalled
                        ? "Ready"
                        : missingRuntimeMessage,
                });
            }
        }

        sealed class StubRuntimeProvisioningService : ISingerSetupRuntimeProvisioningService {
            public StubRuntimeProvisioningService(bool canProvisionFromBundle, bool runtimeInstalled = false) {
                CanProvisionFromBundle = canProvisionFromBundle;
                RuntimeInstalled = runtimeInstalled;
            }

            public bool CanProvisionFromBundle { get; }
            public bool RuntimeInstalled { get; private set; }
            public int EnsureCallCount { get; private set; }

            public SingerSetupRuntimeProvisioningStatus GetStatus() {
                return new SingerSetupRuntimeProvisioningStatus {
                    TargetRuntimeRoot = "/runtime",
                    BundledRuntimeRoot = CanProvisionFromBundle ? "/bundle" : string.Empty,
                    RuntimeInstalled = RuntimeInstalled,
                    CanProvisionFromBundle = !RuntimeInstalled && CanProvisionFromBundle,
                    Summary = RuntimeInstalled ? "Ready" : "Runtime missing",
                };
            }

            public SingerSetupRuntimeProvisioningStatus EnsureRuntimeAvailable(bool overwrite = false) {
                EnsureCallCount++;
                if (!CanProvisionFromBundle) {
                    throw new DirectoryNotFoundException("Bundled singer setup tools were not found.");
                }
                RuntimeInstalled = true;
                return GetStatus();
            }
        }
    }
}
