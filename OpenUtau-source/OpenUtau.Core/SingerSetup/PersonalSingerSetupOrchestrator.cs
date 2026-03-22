using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUtau.Core.SingerSetup {
    public sealed class PersonalSingerSetupContinuationResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public PersonalSingerWorkflowStep ExecutedStep { get; init; }
        public bool SingerInstalled { get; init; }
        public string InstalledSingerPath { get; init; } = string.Empty;
    }

    public sealed class PersonalSingerStage1ContinuationResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public IReadOnlyList<PersonalSingerWorkflowStep> ExecutedSteps { get; init; } =
            Array.Empty<PersonalSingerWorkflowStep>();
        public bool Stage1Completed { get; init; }
    }

    public sealed class PersonalSingerSetupOrchestrator {
        readonly SingerSetupSessionStore sessionStore;
        readonly PersonalSingerSetupService setupService;
        readonly IVoiceDatasetPreparationService datasetPreparationService;
        readonly IPersonalSingerTrainingService trainingService;
        readonly IPersonalSingerStage1DemoService stage1DemoService;
        readonly IPersonalSingerPackageBuildService packageBuildService;
        readonly PersonalSingerWorkflowPlanner workflowPlanner;
        readonly ISingerSetupRuntimeStatusService runtimeStatusService;
        readonly ISingerSetupRuntimeProvisioningService runtimeProvisioningService;

        public PersonalSingerSetupOrchestrator(
            SingerSetupSessionStore? sessionStore = null,
            PersonalSingerSetupService? setupService = null,
            IVoiceDatasetPreparationService? datasetPreparationService = null,
            IPersonalSingerTrainingService? trainingService = null,
            IPersonalSingerStage1DemoService? stage1DemoService = null,
            IPersonalSingerPackageBuildService? packageBuildService = null,
            PersonalSingerWorkflowPlanner? workflowPlanner = null,
            ISingerSetupRuntimeStatusService? runtimeStatusService = null,
            ISingerSetupRuntimeProvisioningService? runtimeProvisioningService = null) {
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.setupService = setupService ?? new PersonalSingerSetupService(this.sessionStore);
            this.datasetPreparationService = datasetPreparationService ?? new VoiceDatasetPreparationService();
            this.trainingService = trainingService ?? new PersonalSingerTrainingService();
            this.stage1DemoService = stage1DemoService ?? new PersonalSingerStage1DemoService();
            this.packageBuildService = packageBuildService ?? new PersonalSingerPackageBuildService();
            this.workflowPlanner = workflowPlanner ?? new PersonalSingerWorkflowPlanner();
            this.runtimeStatusService = runtimeStatusService ?? new SingerSetupRuntimeStatusService();
            this.runtimeProvisioningService = runtimeProvisioningService ?? new SingerSetupRuntimeProvisioningService();
        }

        public async Task<PersonalSingerStage1ContinuationResult> ContinueStage1Async(
            string sessionId,
            PersonalSingerStage1DemoRequest demoRequest,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            if (demoRequest == null) {
                throw new ArgumentNullException(nameof(demoRequest));
            }

            var session = setupService.TryLoadSession(sessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to continue.");
            var executedSteps = new List<PersonalSingerWorkflowStep>();

            if (!IsStage1Completed(session) &&
                !string.Equals(session.OnboardingStage, SingerSetupOnboardingStageNames.Stage1InProgress, StringComparison.OrdinalIgnoreCase)) {
                session.OnboardingStage = SingerSetupOnboardingStageNames.Stage1InProgress;
                session.LastError = string.Empty;
                sessionStore.Save(session);
            }

            while (!IsStage1Completed(session)) {
                cancellationToken.ThrowIfCancellationRequested();
                var plan = workflowPlanner.BuildPlan(session);
                switch (plan.NextStep) {
                    case PersonalSingerWorkflowStep.PrepareDataset:
                    case PersonalSingerWorkflowStep.PrepareTrainingWorkspace:
                    case PersonalSingerWorkflowStep.TrainVoiceModel:
                        var continuation = await ContinueAsync(sessionId, cancellationToken, progress);
                        session = continuation.Session;
                        executedSteps.Add(continuation.ExecutedStep);
                        break;
                    case PersonalSingerWorkflowStep.BuildSingerPackage:
                    case PersonalSingerWorkflowStep.Completed:
                        await EnsureRuntimeAvailableForStage1DemoAsync(session, cancellationToken, progress);
                        var demoResult = await stage1DemoService.RunAsync(new PersonalSingerStage1DemoRequest {
                            SessionId = sessionId,
                            ModelPath = string.IsNullOrWhiteSpace(demoRequest.ModelPath)
                                ? session.TrainedModelPath
                                : demoRequest.ModelPath,
                            AcapellaPath = demoRequest.AcapellaPath,
                            InstrumentalPath = demoRequest.InstrumentalPath,
                        }, cancellationToken, progress);
                        session = demoResult.Session;
                        executedSteps.Add(PersonalSingerWorkflowStep.GenerateStage1Demo);
                        break;
                    case PersonalSingerWorkflowStep.None:
                    default:
                        throw new InvalidOperationException("Stage 1 does not have a saved starting point yet.");
                }
                session = setupService.TryLoadSession(sessionId) ?? session;
            }

            return new PersonalSingerStage1ContinuationResult {
                Session = session,
                ExecutedSteps = executedSteps,
                Stage1Completed = true,
            };
        }

        public async Task<PersonalSingerSetupContinuationResult> ContinueAsync(
            string sessionId,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            var session = setupService.TryLoadSession(sessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to continue.");
            var plan = workflowPlanner.BuildPlan(session);
            switch (plan.NextStep) {
                case PersonalSingerWorkflowStep.PrepareDataset:
                    var datasetResult = datasetPreparationService.Prepare(session);
                    return new PersonalSingerSetupContinuationResult {
                        Session = datasetResult.Session,
                        ExecutedStep = PersonalSingerWorkflowStep.PrepareDataset,
                    };
                case PersonalSingerWorkflowStep.PrepareTrainingWorkspace:
                    await EnsureRuntimeAvailableForWorkflowStepAsync(
                        session,
                        plan.NextStep,
                        cancellationToken,
                        progress);
                    var trainingWorkspaceResult = trainingService.PrepareTrainingWorkspace(session);
                    return new PersonalSingerSetupContinuationResult {
                        Session = trainingWorkspaceResult.Session,
                        ExecutedStep = PersonalSingerWorkflowStep.PrepareTrainingWorkspace,
                    };
                case PersonalSingerWorkflowStep.TrainVoiceModel:
                    await EnsureRuntimeAvailableForWorkflowStepAsync(
                        session,
                        plan.NextStep,
                        cancellationToken,
                        progress);
                    var trainingResult = await trainingService.TrainModelAsync(
                        session,
                        cancellationToken: cancellationToken,
                        progress: progress);
                    return new PersonalSingerSetupContinuationResult {
                        Session = trainingResult.Session,
                        ExecutedStep = PersonalSingerWorkflowStep.TrainVoiceModel,
                    };
                case PersonalSingerWorkflowStep.BuildSingerPackage:
                    await EnsureRuntimeAvailableForWorkflowStepAsync(
                        session,
                        plan.NextStep,
                        cancellationToken,
                        progress);
                    if (string.IsNullOrWhiteSpace(session.TrainedModelPath)) {
                        throw new InvalidOperationException("Training must finish before your singer can be built.");
                    }
                    var packageResult = await packageBuildService.RunAsync(new PersonalSingerPackageBuildRequest {
                        SessionId = session.SessionId,
                        SingerName = session.SingerName,
                        ModelPath = session.TrainedModelPath,
                        PortraitPath = session.PortraitPath,
                        RegisterSinger = true,
                    }, cancellationToken, progress);
                    return new PersonalSingerSetupContinuationResult {
                        Session = packageResult.Session,
                        ExecutedStep = PersonalSingerWorkflowStep.BuildSingerPackage,
                        SingerInstalled = !string.IsNullOrWhiteSpace(packageResult.InstalledSingerPath),
                        InstalledSingerPath = packageResult.InstalledSingerPath,
                    };
                case PersonalSingerWorkflowStep.Completed:
                    return new PersonalSingerSetupContinuationResult {
                        Session = session,
                        ExecutedStep = PersonalSingerWorkflowStep.Completed,
                        SingerInstalled = session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered),
                        InstalledSingerPath = PersonalSingerPackageBuildService.ResolveInstalledSingerPathForTests(session),
                    };
                default:
                    throw new InvalidOperationException("There is no next setup step to run yet.");
            }
        }

        async Task EnsureRuntimeAvailableForWorkflowStepAsync(
            SingerSetupSession session,
            PersonalSingerWorkflowStep step,
            CancellationToken cancellationToken,
            IProgress<SingerSetupProgressInfo>? progress) {
            if (!RequiresRuntime(step)) {
                return;
            }
            await EnsureRuntimeAvailableAsync(
                session,
                BuildRuntimePreparationMessage(step),
                cancellationToken,
                progress);
        }

        async Task EnsureRuntimeAvailableForStage1DemoAsync(
            SingerSetupSession session,
            CancellationToken cancellationToken,
            IProgress<SingerSetupProgressInfo>? progress) {
            await EnsureRuntimeAvailableAsync(
                session,
                "I'm getting my singer setup tools ready so I can sing your Starstruck cover.",
                cancellationToken,
                progress);
        }

        async Task EnsureRuntimeAvailableAsync(
            SingerSetupSession session,
            string progressMessage,
            CancellationToken cancellationToken,
            IProgress<SingerSetupProgressInfo>? progress) {
            var status = await runtimeStatusService.GetStatusAsync(cancellationToken);
            if (status.RuntimeResolved) {
                if (!string.IsNullOrWhiteSpace(session.LastError)) {
                    session.LastError = string.Empty;
                    sessionStore.Save(session);
                }
                return;
            }
            if (!status.CanInstallPackagedRuntime) {
                throw SaveAndWrapRuntimeFailure(session, status.Summary);
            }

            progress?.Report(new SingerSetupProgressInfo {
                StageKey = SingerSetupProgressStageNames.RuntimeProvisioning,
                Message = progressMessage,
            });

            try {
                var provisioningStatus = await Task.Run(
                    () => runtimeProvisioningService.EnsureRuntimeAvailable(),
                    cancellationToken);
                if (!provisioningStatus.RuntimeInstalled) {
                    throw SaveAndWrapRuntimeFailure(session, provisioningStatus.Summary);
                }
                if (!string.IsNullOrWhiteSpace(session.LastError)) {
                    session.LastError = string.Empty;
                    sessionStore.Save(session);
                }
            } catch (OperationCanceledException) {
                throw;
            } catch (SingerSetupUserFacingException) {
                throw;
            } catch (Exception ex) {
                throw SaveAndWrapRuntimeFailure(session, ex.Message, ex);
            }
        }

        SingerSetupUserFacingException SaveAndWrapRuntimeFailure(
            SingerSetupSession session,
            string technicalDetails,
            Exception? innerException = null) {
            session.LastError = technicalDetails;
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I couldn't get the singer setup tools ready",
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see what went wrong.",
                technicalDetails,
                innerException);
        }

        static bool RequiresRuntime(PersonalSingerWorkflowStep step) {
            return step == PersonalSingerWorkflowStep.PrepareTrainingWorkspace
                || step == PersonalSingerWorkflowStep.TrainVoiceModel
                || step == PersonalSingerWorkflowStep.BuildSingerPackage;
        }

        static string BuildRuntimePreparationMessage(PersonalSingerWorkflowStep step) {
            return step switch {
                PersonalSingerWorkflowStep.PrepareTrainingWorkspace
                    or PersonalSingerWorkflowStep.TrainVoiceModel =>
                    "I'm getting my singer setup tools ready on this computer before Stage 1 continues.",
                PersonalSingerWorkflowStep.BuildSingerPackage =>
                    "I'm getting my singer setup tools ready so I can keep building your voicebank.",
                _ => "I'm getting my singer setup tools ready on this computer.",
            };
        }

        static bool IsStage1Completed(SingerSetupSession session) {
            return session.HasCheckpoint(SingerSetupCheckpointNames.DemoMixCreated) &&
                !string.IsNullOrWhiteSpace(session.GeneratedDemoMixPath) &&
                File.Exists(session.GeneratedDemoMixPath);
        }
    }
}
