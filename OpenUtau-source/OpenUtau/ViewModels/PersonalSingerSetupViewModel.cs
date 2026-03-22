using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DynamicData.Binding;
using OpenUtau.Core.Platform;
using OpenUtau.Core;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Util;
using ReactiveUI.Fody.Helpers;

namespace OpenUtau.App.ViewModels {
    public sealed class PersonalSingerCheckpointViewModel {
        public string Name { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public bool IsCompleted { get; init; }
        public bool IsCurrent { get; init; }
        public string StateLabel { get; init; } = string.Empty;
        public bool HasStateLabel => !string.IsNullOrWhiteSpace(StateLabel);
    }

    public sealed class PersonalSingerRuntimeComponentViewModel {
        public string Name { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public string StateLabel { get; init; } = string.Empty;
        public bool IsReady { get; init; }
    }

    public sealed class PersonalSingerSetupViewModel : ViewModelBase {
        readonly PersonalSingerSetupService setupService;
        readonly VoiceDatasetPreparationService datasetPreparationService;
        readonly PersonalSingerTrainingService trainingService;
        readonly PersonalSingerPackageBuildService packageBuildService;
        readonly ISingerSetupRuntimeStatusService runtimeStatusService;
        readonly ISingerSetupRuntimeSupportService runtimeSupportService;
        readonly ISingerSetupRuntimeProvisioningService runtimeProvisioningService;
        readonly PersonalSingerWorkflowPlanner workflowPlanner;
        readonly PersonalSingerSetupOrchestrator orchestrator;
        readonly IExternalResourceOpener externalResourceOpener;
        readonly ObservableCollectionExtended<PersonalSingerCheckpointViewModel> checkpoints =
            new ObservableCollectionExtended<PersonalSingerCheckpointViewModel>();
        readonly ObservableCollectionExtended<PersonalSingerRuntimeComponentViewModel> runtimeComponents =
            new ObservableCollectionExtended<PersonalSingerRuntimeComponentViewModel>();
        CancellationTokenSource? activeWorkCancellation;

        [Reactive] public int Step { get; set; }
        [Reactive] public string SingerName { get; set; } = "My Singer";
        [Reactive] public string VoiceInputPath { get; set; } = string.Empty;
        [Reactive] public string ValidationTitle { get; set; } = string.Empty;
        [Reactive] public string ValidationMessage { get; set; } = string.Empty;
        [Reactive] public bool ValidationFailed { get; set; }
        [Reactive] public bool HasValidationResult { get; set; }
        [Reactive] public bool HasLatestSession { get; set; }
        [Reactive] public string LatestSessionTitle { get; set; } = string.Empty;
        [Reactive] public string LatestSessionDescription { get; set; } = string.Empty;
        [Reactive] public string StatusTitle { get; set; } = string.Empty;
        [Reactive] public string StatusDescription { get; set; } = string.Empty;
        [Reactive] public string CurrentSessionId { get; set; } = string.Empty;
        [Reactive] public string CurrentCheckpoint { get; set; } = string.Empty;
        [Reactive] public string CurrentCheckpointDisplay { get; set; } = string.Empty;
        [Reactive] public string LastError { get; set; } = string.Empty;
        [Reactive] public bool HasLastError { get; set; }
        [Reactive] public bool ShowValidationHint { get; set; } = true;
        [Reactive] public string RuntimeStatusTitle { get; set; } = string.Empty;
        [Reactive] public string RuntimeStatusDescription { get; set; } = string.Empty;
        [Reactive] public string RuntimeStatusDetails { get; set; } = string.Empty;
        [Reactive] public bool HasRuntimeStatusDetails { get; set; }
        [Reactive] public bool CanInstallPackagedRuntime { get; set; }
        [Reactive] public bool HasRuntimeDiagnostics { get; set; }
        [Reactive] public bool ShowRuntimeDiagnostics { get; set; }
        [Reactive] public string RuntimeDetailsButtonText { get; set; } = string.Empty;
        [Reactive] public bool RuntimeReady { get; set; }
        [Reactive] public string RuntimeFolderPath { get; set; } = string.Empty;
        [Reactive] public string DependencyFolderPath { get; set; } = string.Empty;
        [Reactive] public bool CanOpenRuntimeFolder { get; set; }
        [Reactive] public bool CanOpenDependencyFolder { get; set; }
        [Reactive] public string NextActionTitle { get; set; } = string.Empty;
        [Reactive] public string NextActionDescription { get; set; } = string.Empty;
        [Reactive] public string NextActionButtonText { get; set; } = string.Empty;
        [Reactive] public bool HasNextAction { get; set; }
        [Reactive] public bool CanRunNextAction { get; set; }
        [Reactive] public bool CanPrepareDataset { get; set; }
        [Reactive] public bool CanPrepareTrainingWorkspace { get; set; }
        [Reactive] public bool CanStartTraining { get; set; }
        [Reactive] public bool CanBuildSampleSinger { get; set; }
        [Reactive] public bool CanBuildFullSinger { get; set; }
        [Reactive] public string SessionWorkingDirectory { get; set; } = string.Empty;
        [Reactive] public bool CanOpenSessionFolder { get; set; }
        [Reactive] public bool CanOpenInstalledSingerFolder { get; set; }
        [Reactive] public bool CanStartComposing { get; set; }
        [Reactive] public bool IsWorking { get; set; }
        [Reactive] public bool CanCancelWork { get; set; }
        [Reactive] public string WorkingStatus { get; set; } = string.Empty;
        [Reactive] public string InstalledSingerPath { get; set; } = string.Empty;
        [Reactive] public string InstalledSingerId { get; set; } = string.Empty;
        [Reactive] public string CloseActionText { get; set; } = ThemeManager.GetString("onboarding.close");

        public ObservableCollection<PersonalSingerCheckpointViewModel> Checkpoints => checkpoints;
        public ObservableCollection<PersonalSingerRuntimeComponentViewModel> RuntimeComponents => runtimeComponents;
        public SingerSetupChoice ResultChoice { get; private set; }

        public PersonalSingerSetupViewModel(
            PersonalSingerSetupService? setupService = null,
            VoiceDatasetPreparationService? datasetPreparationService = null,
            PersonalSingerTrainingService? trainingService = null,
            PersonalSingerPackageBuildService? packageBuildService = null,
            ISingerSetupRuntimeStatusService? runtimeStatusService = null,
            ISingerSetupRuntimeSupportService? runtimeSupportService = null,
            ISingerSetupRuntimeProvisioningService? runtimeProvisioningService = null,
            PersonalSingerWorkflowPlanner? workflowPlanner = null,
            PersonalSingerSetupOrchestrator? orchestrator = null,
            IExternalResourceOpener? externalResourceOpener = null) {
            this.setupService = setupService ?? new PersonalSingerSetupService();
            this.datasetPreparationService = datasetPreparationService ?? new VoiceDatasetPreparationService();
            this.trainingService = trainingService ?? new PersonalSingerTrainingService();
            this.packageBuildService = packageBuildService ?? new PersonalSingerPackageBuildService();
            this.runtimeStatusService = runtimeStatusService ?? new SingerSetupRuntimeStatusService();
            this.runtimeSupportService = runtimeSupportService ?? new SingerSetupRuntimeSupportService();
            this.runtimeProvisioningService = runtimeProvisioningService ?? new SingerSetupRuntimeProvisioningService();
            this.workflowPlanner = workflowPlanner ?? new PersonalSingerWorkflowPlanner();
            this.orchestrator = orchestrator ?? new PersonalSingerSetupOrchestrator(
                setupService: this.setupService,
                datasetPreparationService: this.datasetPreparationService,
                trainingService: this.trainingService,
                packageBuildService: this.packageBuildService,
                workflowPlanner: this.workflowPlanner);
            this.externalResourceOpener = externalResourceOpener ?? new SystemExternalResourceOpener();
            RefreshLatestSessionSummary();
            BuildCheckpointList(null);
            _ = RefreshRuntimeStatusAsync();
        }

        public void BeginBuild() {
            Step = 1;
            ValidationTitle = string.Empty;
            ValidationMessage = string.Empty;
            ValidationFailed = false;
            HasValidationResult = false;
            ShowValidationHint = true;
        }

        public void GoBack() {
            if (Step > 0) {
                Step--;
            }
        }

        public void UseLuluNow() {
            ResultChoice = SingerSetupChoice.UseLuluNow;
            var session = setupService.RecordUseLuluNow(CurrentSessionId);
            ApplySession(session);
        }

        public void ResumeLatestSession() {
            var session = setupService.TryGetLatestBuildSession();
            if (session == null) {
                RefreshLatestSessionSummary();
                return;
            }
            ApplySession(session);
            Step = 2;
        }

        public void ValidateAndSave() {
            var result = setupService.ValidateAndSaveBuildChoice(SingerName, VoiceInputPath, CurrentSessionId);
            ResultChoice = SingerSetupChoice.BuildMyOwnSinger;
            ApplySession(result.Session);
            ValidationFailed = false;
            HasValidationResult = true;
            ShowValidationHint = false;
            ValidationTitle = "Voice sample saved";
            ValidationMessage =
                $"{result.Validation.AudioFileCount} usable audio file(s) found in {result.Validation.InputKind}."
                + AppendDetailSentence(result.Validation.WarningMessage);
            Step = 2;
        }

        public void PrepareDataset() {
            var session = setupService.TryLoadSession(CurrentSessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to prepare.");
            var result = datasetPreparationService.Prepare(session);
            ApplySession(result.Session);
            ValidationFailed = false;
            HasValidationResult = true;
            ShowValidationHint = false;
            ValidationTitle = "Dataset prepared";
            ValidationMessage =
                $"{result.AudioFileCount} audio file(s) copied into the training dataset."
                + AppendDetailSentence(result.WarningMessage);
        }

        public void PrepareTrainingWorkspace() {
            var session = setupService.TryLoadSession(CurrentSessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to prepare for training.");
            var result = trainingService.PrepareTrainingWorkspace(session);
            ApplySession(result.Session);
            ValidationFailed = false;
            HasValidationResult = true;
            ShowValidationHint = false;
            ValidationTitle = "Training setup ready";
            ValidationMessage = "LULUvx saved the training workspace, so voice training can continue from here later.";
        }

        public async Task StartTrainingAsync() {
            var session = setupService.TryLoadSession(CurrentSessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to train.");
            BeginWork("Voice training is running on this computer. Timing depends on your hardware.");
            try {
                var result = await trainingService.TrainModelAsync(
                    session,
                    cancellationToken: activeWorkCancellation?.Token ?? CancellationToken.None,
                    progress: CreateProgressReporter());
                ApplySession(result.Session);
                ValidationFailed = false;
                HasValidationResult = true;
                ShowValidationHint = false;
                ValidationTitle = "Singer profile ready";
                ValidationMessage = "Your personal singer profile finished training and LULUvx saved the checkpoint.";
            } catch (OperationCanceledException) {
                ApplyPausedState(session);
            } finally {
                EndWork();
            }
        }

        public async Task BuildFullSingerAsync() {
            var session = setupService.TryLoadSession(CurrentSessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to package.");
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained) ||
                string.IsNullOrWhiteSpace(session.TrainedModelPath)) {
                throw new InvalidOperationException("Training must finish before your singer can be built.");
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted)) {
                throw new InvalidOperationException("Build the sample singer first so LULUvx can verify the trained voice before the full package starts.");
            }
            BeginWork("LULUvx is building the full version of your singer using the verified sample checkpoints. Timing depends on your computer.");
            try {
                var result = await packageBuildService.RunAsync(new PersonalSingerPackageBuildRequest {
                    SessionId = session.SessionId,
                    SingerName = session.SingerName,
                    ModelPath = session.TrainedModelPath,
                    PortraitPath = session.PortraitPath,
                    RegisterSinger = true,
                }, cancellationToken: activeWorkCancellation?.Token ?? CancellationToken.None,
                    progress: CreateProgressReporter());
                SingerManager.Inst.SearchAllSingers();
                DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
                ApplySession(result.Session);
                ValidationFailed = false;
                HasValidationResult = true;
                ShowValidationHint = false;
                ValidationTitle = "Personal singer ready";
                ValidationMessage =
                    $"{result.ConvertedItems.Count} voice assets were converted and installed as your personal singer.";
            } catch (OperationCanceledException) {
                ApplyPausedState(session);
            } finally {
                EndWork();
            }
        }

        public async Task RunNextActionAsync() {
            if (IsWorking) {
                return;
            }
            var session = setupService.TryLoadSession(CurrentSessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to continue.");
            var plan = workflowPlanner.BuildPlan(session);
            if (plan.NextStep == PersonalSingerWorkflowStep.Completed) {
                OpenInstalledSingerFolder();
                return;
            }
            BeginWork("LULUvx is continuing your personal singer setup.");
            try {
                var result = await orchestrator.ContinueAsync(
                    session.SessionId,
                    cancellationToken: activeWorkCancellation?.Token ?? CancellationToken.None,
                    progress: CreateProgressReporter());
                if (result.SingerInstalled) {
                    SingerManager.Inst.SearchAllSingers();
                    DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
                }
                ApplySession(result.Session);
                ValidationFailed = false;
                HasValidationResult = true;
                ShowValidationHint = false;
                switch (result.ExecutedStep) {
                    case PersonalSingerWorkflowStep.PrepareDataset:
                        ValidationTitle = "Dataset prepared";
                        ValidationMessage = GetStageDetail(
                            result.Session,
                            PersonalSingerWorkflowStage.Dataset,
                            "LULUvx copied your recordings into a reusable training dataset.");
                        break;
                    case PersonalSingerWorkflowStep.PrepareTrainingWorkspace:
                        ValidationTitle = "Training setup ready";
                        ValidationMessage = GetStageDetail(
                            result.Session,
                            PersonalSingerWorkflowStage.TrainingSetup,
                            "LULUvx saved the training workspace so longer steps can resume later.");
                        break;
                    case PersonalSingerWorkflowStep.TrainVoiceModel:
            ValidationTitle = "Singer profile ready";
                        ValidationMessage = GetStageDetail(
                            result.Session,
                            PersonalSingerWorkflowStage.VoiceTraining,
                "Your personal singer profile finished training and LULUvx saved the checkpoint.");
                        break;
                    case PersonalSingerWorkflowStep.BuildSampleSinger:
                        ValidationTitle = "Sample singer ready";
                        ValidationMessage = GetStageDetail(
                            result.Session,
                            PersonalSingerWorkflowStage.SampleBuild,
                            "LULUvx finished the representative sample build, so the full singer can continue from these saved checkpoints.");
                        break;
                    case PersonalSingerWorkflowStep.BuildSingerPackage:
                        ValidationTitle = "Personal singer ready";
                        ValidationMessage = GetStageDetail(
                            result.Session,
                            PersonalSingerWorkflowStage.Installed,
                            "Your personal singer was built and installed in LULUvx.");
                        break;
                }
            } catch (OperationCanceledException) {
                ApplyPausedState(setupService.TryLoadSession(session.SessionId) ?? session);
            } finally {
                EndWork();
            }
        }

        public void CancelCurrentWork() {
            if (!IsWorking || activeWorkCancellation == null || activeWorkCancellation.IsCancellationRequested) {
                return;
            }
            WorkingStatus = "Stopping after the last safe checkpoint LULUvx can preserve.";
            CanCancelWork = false;
            activeWorkCancellation.Cancel();
        }

        public void OpenInstalledSingerFolder() {
            if (string.IsNullOrWhiteSpace(InstalledSingerPath) || !Directory.Exists(InstalledSingerPath)) {
                throw new DirectoryNotFoundException("The installed singer folder is not available yet.");
            }
            externalResourceOpener.OpenFolder(InstalledSingerPath);
        }

        public void OpenRuntimeFolder() {
            if (string.IsNullOrWhiteSpace(RuntimeFolderPath)) {
                throw new DirectoryNotFoundException("The singer setup tools folder is not available.");
            }
            Directory.CreateDirectory(RuntimeFolderPath);
            externalResourceOpener.OpenFolder(RuntimeFolderPath);
        }

        public void ToggleRuntimeDiagnostics() {
            ShowRuntimeDiagnostics = !ShowRuntimeDiagnostics;
            UpdateRuntimeDiagnosticsButtonText();
        }

        public void OpenDependencyFolder() {
            if (string.IsNullOrWhiteSpace(DependencyFolderPath)) {
                throw new DirectoryNotFoundException("The dependency folder is not available.");
            }
            Directory.CreateDirectory(DependencyFolderPath);
            externalResourceOpener.OpenFolder(DependencyFolderPath);
        }

        public bool CanStartComposingWithInstalledSinger() {
            return !string.IsNullOrWhiteSpace(InstalledSingerId)
                && !string.IsNullOrWhiteSpace(InstalledSingerPath)
                && Directory.Exists(InstalledSingerPath);
        }

        public void OpenSessionFolder() {
            if (string.IsNullOrWhiteSpace(SessionWorkingDirectory) || !Directory.Exists(SessionWorkingDirectory)) {
                throw new DirectoryNotFoundException("The saved singer setup folder is not available yet.");
            }
            externalResourceOpener.OpenFolder(SessionWorkingDirectory);
        }

        public async Task RefreshRuntimeStatusAsync() {
            RuntimeStatusTitle = "Checking singer setup tools";
            RuntimeStatusDescription = "LULUvx is checking the local training and build tools on this computer.";
            RuntimeStatusDetails = string.Empty;
            HasRuntimeStatusDetails = false;
            HasRuntimeDiagnostics = false;
            ShowRuntimeDiagnostics = false;
            UpdateRuntimeDiagnosticsButtonText();
            var runtimePaths = runtimeSupportService.GetPaths();
            RuntimeFolderPath = runtimePaths.PreferredRuntimeRoot;
            DependencyFolderPath = runtimePaths.DependencyRoot;
            CanOpenRuntimeFolder = !string.IsNullOrWhiteSpace(RuntimeFolderPath);
            CanOpenDependencyFolder = !string.IsNullOrWhiteSpace(DependencyFolderPath);
            var status = await runtimeStatusService.GetStatusAsync();
            RuntimeReady = status.CanTrainLocally;
            CanInstallPackagedRuntime = status.CanInstallPackagedRuntime;
            RuntimeStatusTitle = status.Title;
            RuntimeStatusDescription = status.Summary;
            RuntimeStatusDetails = string.Join(Environment.NewLine, status.Notes);
            HasRuntimeStatusDetails = !string.IsNullOrWhiteSpace(RuntimeStatusDetails);
            runtimeComponents.Clear();
            runtimeComponents.AddRange(status.Components.Select(component => new PersonalSingerRuntimeComponentViewModel {
                Name = component.Name,
                Detail = component.Detail,
                StateLabel = component.StateLabel,
                IsReady = component.IsReady,
            }));
            HasRuntimeDiagnostics = runtimeComponents.Count > 0 || HasRuntimeStatusDetails;
            ShowRuntimeDiagnostics = HasRuntimeDiagnostics && !status.CanTrainLocally;
            UpdateRuntimeDiagnosticsButtonText();
            var session = setupService.TryLoadSession(CurrentSessionId);
            if (session != null) {
                UpdateNextAction(session, workflowPlanner.BuildPlan(session));
            }
        }

        public async Task InstallPackagedRuntimeAsync() {
            BeginWork("LULUvx is preparing the singer setup tools on this computer.");
            try {
                await Task.Run(() => runtimeProvisioningService.EnsureRuntimeAvailable(),
                    activeWorkCancellation?.Token ?? CancellationToken.None);
                ValidationFailed = false;
                HasValidationResult = true;
                ShowValidationHint = false;
                ValidationTitle = "Singer setup tools ready";
                ValidationMessage = "LULUvx prepared the packaged singer setup tools for personal singer setup.";
                await RefreshRuntimeStatusAsync();
            } finally {
                EndWork();
            }
        }

        public void SetValidationFailure(string message) {
            ValidationFailed = true;
            HasValidationResult = true;
            ShowValidationHint = false;
            ValidationTitle = "Check your voice sample";
            ValidationMessage = message;
        }

        void ApplySession(SingerSetupSession session) {
            CurrentSessionId = session.SessionId;
            CurrentCheckpoint = session.CurrentCheckpoint;
            CurrentCheckpointDisplay = GetFriendlyCheckpointName(session.CurrentCheckpoint);
            SingerName = string.IsNullOrWhiteSpace(session.SingerName) ? SingerName : session.SingerName;
            VoiceInputPath = session.SourcePath;
            LastError = session.LastError;
            HasLastError = !string.IsNullOrWhiteSpace(session.LastError);
            _ = RefreshRuntimeStatusAsync();
            var workflowPlan = workflowPlanner.BuildPlan(session);
            CanPrepareDataset = session.Choice == SingerSetupChoice.BuildMyOwnSinger
                && session.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated)
                && !session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
            CanPrepareTrainingWorkspace = session.Choice == SingerSetupChoice.BuildMyOwnSinger
                && session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared)
                && !session.HasCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared);
            CanStartTraining = session.Choice == SingerSetupChoice.BuildMyOwnSinger
                && session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared)
                && !session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained);
            CanBuildSampleSinger = session.Choice == SingerSetupChoice.BuildMyOwnSinger
                && session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained)
                && !session.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted);
            CanBuildFullSinger = session.Choice == SingerSetupChoice.BuildMyOwnSinger
                && session.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted)
                && !session.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted);
            SessionWorkingDirectory = session.WorkingDirectory;
            CanOpenSessionFolder = !string.IsNullOrWhiteSpace(SessionWorkingDirectory)
                && Directory.Exists(SessionWorkingDirectory);
            InstalledSingerPath = TryGetCheckpointMetadata(session, SingerSetupCheckpointNames.SingerRegistered, "installed_path");
            InstalledSingerId = session.RegisteredSingerId ?? string.Empty;
            CanOpenInstalledSingerFolder = !string.IsNullOrWhiteSpace(InstalledSingerPath)
                && Directory.Exists(InstalledSingerPath);
            CanStartComposing = CanStartComposingWithInstalledSinger();
            CloseActionText = ThemeManager.GetString("onboarding.close");
            StatusTitle = GetStatusTitle(session);
            StatusDescription = GetStatusDescription(session);
            UpdateNextAction(session, workflowPlan);
            BuildCheckpointList(session, workflowPlan.CurrentStage);
            RefreshLatestSessionSummary();
        }

        void RefreshLatestSessionSummary() {
            var latestSession = setupService.TryGetLatestBuildSession();
            HasLatestSession = latestSession != null;
            if (latestSession == null) {
                LatestSessionTitle = string.Empty;
                LatestSessionDescription = string.Empty;
                return;
            }

            LatestSessionTitle = string.IsNullOrWhiteSpace(latestSession.SingerName)
                ? "Resume saved singer setup"
                : $"Resume {latestSession.SingerName}";
            LatestSessionDescription =
                $"Last checkpoint: {GetLatestCheckpointSummary(latestSession)}";
        }

        void BuildCheckpointList(SingerSetupSession? session) {
            BuildCheckpointList(session, PersonalSingerWorkflowStage.None);
        }

        void BuildCheckpointList(
            SingerSetupSession? session,
            PersonalSingerWorkflowStage currentStage) {
            checkpoints.Clear();
            checkpoints.AddRange(new[] {
                CreateStageCheckpoint(
                    "Voice sample",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.VoiceInput,
                        "Checked and saved before any long-running work starts."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated) ?? false,
                    currentStage == PersonalSingerWorkflowStage.VoiceInput),
                CreateStageCheckpoint(
                    "Dataset",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.Dataset,
                        "Prepared from your uploaded recordings so setup can resume cleanly later."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared) ?? false,
                    currentStage == PersonalSingerWorkflowStage.Dataset),
                CreateStageCheckpoint(
                    "Training setup",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.TrainingSetup,
                        "Workspace saved so voice training can continue from the last checkpoint."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared) ?? false,
                    currentStage == PersonalSingerWorkflowStage.TrainingSetup),
                CreateStageCheckpoint(
                    "Voice training",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.VoiceTraining,
                        "Your personal singer profile is trained locally on this computer."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained) ?? false,
                    currentStage == PersonalSingerWorkflowStage.VoiceTraining),
                CreateStageCheckpoint(
                    "Sample build",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.SampleBuild,
                        "A representative part of your singer is built first so LULUvx can verify the result."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted) ?? false,
                    currentStage == PersonalSingerWorkflowStage.SampleBuild),
                CreateStageCheckpoint(
                    "Singer build",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.SingerBuild,
                        "The full version of your singer is being built for regular use in projects."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted) ?? false,
                    currentStage == PersonalSingerWorkflowStage.SingerBuild),
                CreateStageCheckpoint(
                    "Ready in LULUvx",
                    GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.Installed,
                        "Installed like a normal singer so you can use it in projects afterward."),
                    session?.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered) ?? false,
                    currentStage == PersonalSingerWorkflowStage.Installed),
            });
        }

        static PersonalSingerCheckpointViewModel CreateStageCheckpoint(
            string name,
            string detail,
            bool isCompleted,
            bool isCurrent) {
            var stateLabel = isCurrent
                ? "current"
                : isCompleted ? "done" : string.Empty;
            return new PersonalSingerCheckpointViewModel {
                Name = name,
                Detail = detail,
                IsCompleted = isCompleted,
                IsCurrent = isCurrent,
                StateLabel = stateLabel,
            };
        }

        static string GetStatusTitle(SingerSetupSession session) {
            return session.Choice switch {
                SingerSetupChoice.UseLuluNow => "LULU is ready",
                SingerSetupChoice.BuildMyOwnSinger => string.IsNullOrWhiteSpace(session.CurrentCheckpoint)
                    ? "Setup started"
                    : $"Saved at {GetFriendlyCheckpointName(session.CurrentCheckpoint)}",
                _ => "Singer setup",
            };
        }

        static string GetStatusDescription(SingerSetupSession session) {
            if (session.Choice == SingerSetupChoice.UseLuluNow) {
                return "You can start composing with the built-in LULU singer right away.";
            }
            if (!string.IsNullOrWhiteSpace(session.LastError)) {
                return session.LastError;
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered)) {
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.Installed,
                    "Your personal singer is installed in LULUvx and behaves like a normal singer.");
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted)) {
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.SingerBuild,
                    "Your singer package is ready, and LULUvx is finishing the install step.");
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted)) {
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.SampleBuild,
                    "The representative sample singer is ready. LULUvx can continue from here to build the full singer package.");
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained)) {
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.VoiceTraining,
                    "Your personal singer profile is ready. LULUvx can build a representative sample singer before the full package starts.");
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared)) {
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.TrainingSetup,
                    "The training workspace is saved, so voice training can resume from here later.");
            }
            if (session.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated)) {
                if (session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared)) {
                    return GetStageDetail(
                        session,
                        PersonalSingerWorkflowStage.Dataset,
                        "Your training dataset is prepared. LULUvx can set up voice training from here.");
                }
                return GetStageDetail(
                    session,
                    PersonalSingerWorkflowStage.VoiceInput,
                    "Your voice sample is validated and saved. LULUvx can continue from here instead of starting over.");
            }
            return "Choose a voice sample to begin your personal singer setup.";
        }

        static string TryGetCheckpointMetadata(
            SingerSetupSession session,
            string checkpointName,
            string key) {
            if (session == null) {
                return string.Empty;
            }
            return session.CompletedCheckpoints
                .FirstOrDefault(checkpoint => string.Equals(checkpoint.Name, checkpointName, StringComparison.OrdinalIgnoreCase))
                ?.Metadata.TryGetValue(key, out var value) == true
                    ? value
                    : string.Empty;
        }

        static string GetFriendlyCheckpointName(string checkpointName) {
            return checkpointName switch {
                SingerSetupCheckpointNames.VoiceInputValidated => "Voice sample",
                SingerSetupCheckpointNames.DatasetPrepared => "Dataset",
                SingerSetupCheckpointNames.TrainingWorkspacePrepared => "Training setup",
                SingerSetupCheckpointNames.DatasetPreprocessed => "Voice training",
                SingerSetupCheckpointNames.PitchExtracted => "Voice training",
                SingerSetupCheckpointNames.FeaturesExtracted => "Voice training",
                SingerSetupCheckpointNames.TrainingFileListCreated => "Voice training",
                SingerSetupCheckpointNames.ModelTrained => "Voice training",
                SingerSetupCheckpointNames.PackageBaseCopied => "Sample build",
                SingerSetupCheckpointNames.ConversionManifestCreated => "Sample build",
                SingerSetupCheckpointNames.RepresentativeSubsetConverted => "Sample build",
                SingerSetupCheckpointNames.FullConversionManifestCreated => "Singer build",
                SingerSetupCheckpointNames.FullSingerConverted => "Singer build",
                SingerSetupCheckpointNames.SingerRegistered => "Ready in LULUvx",
                _ => string.IsNullOrWhiteSpace(checkpointName) ? "the beginning" : checkpointName,
            };
        }

        static string GetLatestCheckpointSummary(SingerSetupSession session) {
            var stage = PersonalSingerWorkflowPlanner.MapCheckpointToStage(session.CurrentCheckpoint);
            var stageName = GetFriendlyCheckpointName(session.CurrentCheckpoint);
            var detail = GetStageDetail(session, stage, string.Empty);
            return string.IsNullOrWhiteSpace(detail)
                ? stageName
                : $"{stageName} - {detail}";
        }

        static string GetStageDetail(
            SingerSetupSession? session,
            PersonalSingerWorkflowStage stage,
            string fallback) {
            if (session == null) {
                return fallback;
            }

            var checkpoint = stage switch {
                PersonalSingerWorkflowStage.VoiceInput => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.VoiceInputValidated),
                PersonalSingerWorkflowStage.Dataset => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.DatasetPrepared),
                PersonalSingerWorkflowStage.TrainingSetup => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.TrainingWorkspacePrepared),
                PersonalSingerWorkflowStage.VoiceTraining => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.ModelTrained,
                    SingerSetupCheckpointNames.TrainingFileListCreated,
                    SingerSetupCheckpointNames.FeaturesExtracted,
                    SingerSetupCheckpointNames.PitchExtracted,
                    SingerSetupCheckpointNames.DatasetPreprocessed),
                PersonalSingerWorkflowStage.SampleBuild => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.RepresentativeSubsetConverted,
                    SingerSetupCheckpointNames.ConversionManifestCreated,
                    SingerSetupCheckpointNames.PackageBaseCopied),
                PersonalSingerWorkflowStage.SingerBuild => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.FullSingerConverted,
                    SingerSetupCheckpointNames.FullConversionManifestCreated),
                PersonalSingerWorkflowStage.Installed => TryGetLatestCheckpoint(
                    session,
                    SingerSetupCheckpointNames.SingerRegistered),
                _ => null,
            };
            if (checkpoint == null) {
                return fallback;
            }

            return checkpoint.Name switch {
                SingerSetupCheckpointNames.VoiceInputValidated =>
                    FormatVoiceInputDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.DatasetPrepared =>
                    FormatDatasetDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.TrainingWorkspacePrepared =>
                    FormatTrainingSetupDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.DatasetPreprocessed =>
                    FormatTrainingPrepDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.PitchExtracted =>
                    FormatPitchDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.FeaturesExtracted =>
                    FormatFeatureDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.TrainingFileListCreated =>
                    FormatFileListDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.ModelTrained =>
                    FormatModelDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.PackageBaseCopied =>
                    FormatPackageBaseDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.ConversionManifestCreated =>
                    FormatSampleManifestDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.RepresentativeSubsetConverted =>
                    FormatRepresentativeBuildDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.FullConversionManifestCreated =>
                    FormatFullManifestDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.FullSingerConverted =>
                    FormatFullBuildDetail(checkpoint, fallback),
                SingerSetupCheckpointNames.SingerRegistered =>
                    FormatInstalledDetail(checkpoint, fallback),
                _ => fallback,
            };
        }

        static SingerSetupCheckpoint? TryGetLatestCheckpoint(
            SingerSetupSession session,
            params string[] names) {
            return session.CompletedCheckpoints
                .Where(checkpoint => names.Any(name =>
                    string.Equals(name, checkpoint.Name, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(checkpoint => checkpoint.CompletedAt)
                .FirstOrDefault();
        }

        static string FormatVoiceInputDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (!checkpoint.Metadata.TryGetValue("audio_file_count", out var count)) {
                return fallback;
            }
            checkpoint.Metadata.TryGetValue("input_kind", out var inputKind);
            var detail = string.IsNullOrWhiteSpace(inputKind)
                ? $"{count} audio file(s) validated."
                : $"{count} audio file(s) validated from {inputKind}.";
            checkpoint.Metadata.TryGetValue("warning_message", out var warningMessage);
            return detail + AppendDetailSentence(warningMessage);
        }

        static string FormatDatasetDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (!checkpoint.Metadata.TryGetValue("audio_file_count", out var count)) {
                return fallback;
            }
            var detail = $"{count} audio file(s) copied into the reusable training dataset.";
            checkpoint.Metadata.TryGetValue("warning_message", out var warningMessage);
            return detail + AppendDetailSentence(warningMessage);
        }

        static string FormatTrainingSetupDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            var experiment = checkpoint.Metadata.TryGetValue("experiment_name", out var experimentName)
                ? experimentName
                : string.Empty;
            var sampleRate = checkpoint.Metadata.TryGetValue("sample_rate", out var rate)
                ? rate
                : string.Empty;
            var version = checkpoint.Metadata.TryGetValue("model_version", out var modelVersion)
                ? modelVersion
                : string.Empty;
            if (string.IsNullOrWhiteSpace(experiment) &&
                string.IsNullOrWhiteSpace(sampleRate) &&
                string.IsNullOrWhiteSpace(version)) {
                return fallback;
            }

            var setupLabel = string.Join(
                " / ",
                new[] { sampleRate, version }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
            return string.IsNullOrWhiteSpace(setupLabel)
                ? $"Setup workspace {experiment} is saved."
                : $"Setup workspace {experiment} is saved for {setupLabel}.";
        }

        static string FormatTrainingPrepDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("clip_count", out var count)
                ? $"{count} clip(s) prepared for training."
                : fallback;
        }

        static string FormatPitchDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (checkpoint.Metadata.TryGetValue("skipped", out var skipped) &&
                string.Equals(skipped, "true", StringComparison.OrdinalIgnoreCase)) {
                return "Pitch guidance was skipped for this training setup.";
            }
            if (!checkpoint.Metadata.TryGetValue("f0_count", out var count)) {
                return fallback;
            }
            checkpoint.Metadata.TryGetValue("method", out var method);
            return string.IsNullOrWhiteSpace(method)
                ? $"{count} pitch guidance file(s) prepared."
                : $"{count} pitch guidance file(s) prepared with {method}.";
        }

        static string FormatFeatureDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (!checkpoint.Metadata.TryGetValue("feature_count", out var count)) {
                return fallback;
            }
            checkpoint.Metadata.TryGetValue("feature_dim", out var dim);
            return string.IsNullOrWhiteSpace(dim)
                ? $"{count} voice detail file(s) prepared."
                : $"{count} voice detail file(s) prepared at {dim}-dim.";
        }

        static string FormatFileListDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("entry_count", out var count)
                ? $"{count} training item(s) organized for the next build step."
                : fallback;
        }

        static string FormatModelDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            checkpoint.Metadata.TryGetValue("backend", out var backend);
            if (string.IsNullOrWhiteSpace(backend)) {
                return fallback;
            }
            return $"Your personal singer profile is ready using {backend}.";
        }

        static string FormatPackageBaseDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("package_path", out var packagePath)
                ? $"Sample singer folder {Path.GetFileName(packagePath)} is ready."
                : fallback;
        }

        static string FormatSampleManifestDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("sample_count", out var count)
                ? $"{count} sample(s) planned for the sample singer build."
                : fallback;
        }

        static string FormatRepresentativeBuildDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("completed", out var count)
                ? $"{count} sample(s) prepared for the sample singer."
                : fallback;
        }

        static string FormatFullManifestDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            return checkpoint.Metadata.TryGetValue("sample_count", out var count)
                ? $"{count} sample(s) planned for the full singer build."
                : fallback;
        }

        static string FormatFullBuildDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (!checkpoint.Metadata.TryGetValue("completed", out var count)) {
                return fallback;
            }
            var total = checkpoint.Metadata.TryGetValue("sample_count", out var sampleCount)
                ? sampleCount
                : count;
            return $"{count} of {total} sample(s) prepared for your final singer.";
        }

        static string FormatInstalledDetail(SingerSetupCheckpoint checkpoint, string fallback) {
            if (checkpoint.Metadata.TryGetValue("registered_id", out var registeredId) &&
                !string.IsNullOrWhiteSpace(registeredId)) {
                return $"{registeredId} is installed and ready inside LULUvx.";
            }
            if (checkpoint.Metadata.TryGetValue("installed_path", out var installedPath) &&
                !string.IsNullOrWhiteSpace(installedPath)) {
                return $"{Path.GetFileName(installedPath)} is installed and ready inside LULUvx.";
            }
            return fallback;
        }

        static string AppendDetailSentence(string? detail) {
            return string.IsNullOrWhiteSpace(detail) ? string.Empty : $" {detail}";
        }

        void UpdateNextAction(
            SingerSetupSession session,
            PersonalSingerWorkflowPlan workflowPlan) {
            HasNextAction = true;
            CanRunNextAction = true;
            switch (workflowPlan.NextStep) {
                case PersonalSingerWorkflowStep.PrepareDataset:
                    NextActionTitle = "Prepare your dataset";
                    NextActionDescription =
                        "LULUvx will organize your recordings into a reusable training set and save progress for resume.";
                    NextActionButtonText = "Prepare Dataset";
                    break;
                case PersonalSingerWorkflowStep.PrepareTrainingWorkspace:
                    NextActionTitle = "Set up training";
                    NextActionDescription =
                        "LULUvx will save the setup workspace now so the longer build steps can continue later.";
                    NextActionButtonText = "Set Up Training";
                    break;
                case PersonalSingerWorkflowStep.TrainVoiceModel:
                    NextActionTitle = "Train your singer";
                    NextActionDescription = RuntimeReady
                        ? "LULUvx will train your personal singer on this computer. Timing depends on your hardware."
                        : "Refresh the setup status first. LULUvx needs its local singer-building tools ready before training can start.";
                    NextActionButtonText = "Start Training";
                    CanRunNextAction = RuntimeReady;
                    break;
                case PersonalSingerWorkflowStep.BuildSampleSinger:
                    NextActionTitle = "Build a sample singer";
                    NextActionDescription =
                        "LULUvx will build a small sample version first, so the full singer can continue from a verified checkpoint.";
                    NextActionButtonText = "Build Sample Singer";
                    break;
                case PersonalSingerWorkflowStep.BuildSingerPackage:
                    NextActionTitle = "Build your personal singer";
                    NextActionDescription =
                        "LULUvx will build the full version of your singer, starting from the saved sample-build checkpoint.";
                    NextActionButtonText = "Build Personal Singer";
                    break;
                case PersonalSingerWorkflowStep.Completed:
                    NextActionTitle = "Your singer is ready";
                    NextActionDescription =
                        "The build is finished, and your singer is installed in LULUvx like a normal singer.";
                    NextActionButtonText = "Open Singer Folder";
                    break;
                default:
                    HasNextAction = false;
                    CanRunNextAction = false;
                    NextActionTitle = string.Empty;
                    NextActionDescription = string.Empty;
                    NextActionButtonText = string.Empty;
                    break;
            }

            if (session.Choice != SingerSetupChoice.BuildMyOwnSinger ||
                !session.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated)) {
                HasNextAction = false;
                CanRunNextAction = false;
                NextActionTitle = string.Empty;
                NextActionDescription = string.Empty;
                NextActionButtonText = string.Empty;
            }
        }

        void UpdateRuntimeDiagnosticsButtonText() {
            RuntimeDetailsButtonText = ThemeManager.GetString(
                ShowRuntimeDiagnostics
                    ? "onboarding.status.runtime.details.hide"
                    : "onboarding.status.runtime.details.show");
        }

        IProgress<SingerSetupProgressInfo> CreateProgressReporter() {
            return new Progress<SingerSetupProgressInfo>(update => {
                WorkingStatus = update.Message;
            });
        }

        void BeginWork(string status) {
            EndWork();
            activeWorkCancellation = new CancellationTokenSource();
            IsWorking = true;
            CanCancelWork = true;
            WorkingStatus = status;
        }

        void EndWork() {
            activeWorkCancellation?.Dispose();
            activeWorkCancellation = null;
            IsWorking = false;
            CanCancelWork = false;
            WorkingStatus = string.Empty;
        }

        void ApplyPausedState(SingerSetupSession session) {
            ApplySession(session);
            ValidationFailed = false;
            HasValidationResult = true;
            ShowValidationHint = false;
            ValidationTitle = "Setup paused";
            ValidationMessage =
                "LULUvx stopped after the last completed checkpoint. You can continue again from this step later.";
        }
    }
}
