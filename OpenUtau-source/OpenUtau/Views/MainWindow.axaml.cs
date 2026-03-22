using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenUtau.App.Onboarding;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Analysis;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Format;
using OpenUtau.Core.Platform;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using Serilog;
using Point = Avalonia.Point;

namespace OpenUtau.App.Views {
    public partial class MainWindow : Window, ICmdSubscriber {
        private readonly KeyModifiers cmdKey =
            OS.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        private readonly MainWindowViewModel viewModel;
        private readonly PersonalSingerSetupOrchestrator helloLuluOrchestrator =
            new PersonalSingerSetupOrchestrator();
        private readonly HelloLuluProjectHandoffService helloLuluProjectHandoffService =
            new HelloLuluProjectHandoffService();
        private readonly IExternalResourceOpener externalResourceOpener = new SystemExternalResourceOpener();

        private PianoRollDetachedWindow? pianoRollWindow;
        private PianoRoll? pianoRoll;
        private bool openPianoRollWindow;

        private PartEditState? partEditState;
        private readonly DispatcherTimer timer;
        private readonly DispatcherTimer autosaveTimer;
        private readonly DispatcherTimer helloLuluRevealTimer;
        private string? currentHelloLuluPortraitResource;
        private bool forceClose;
        private bool initialOnboardingChecked;
        private long nextHelloLuluStage1RunId;
        private long activeHelloLuluStage1RunId;
        private long nextHelloLuluStage2RunId;
        private long activeHelloLuluStage2RunId;

        private bool shouldOpenPartsContextMenu;

        private readonly ReactiveCommand<UPart, Unit> PartRenameCommand;
        private readonly ReactiveCommand<UPart, Unit> PartGotoFileCommand;
        private readonly ReactiveCommand<UPart, Unit> PartReplaceAudioCommand;
        private readonly ReactiveCommand<UPart, Unit> PartTranscribeCommand;
        private readonly ReactiveCommand<UPart, Unit> PartMergeCommand;

        public MainWindow() : this(initializeRuntime: true) {
        }

        MainWindow(bool initializeRuntime) {
            Log.Information("Creating main window.");
            InitializeComponent();
            Log.Information("Initialized main window component.");
            DataContext = viewModel = new MainWindowViewModel {
                // give the viewmodel a way to prompt/save using the view's existing method
                AskIfSaveAndContinue = AskIfSaveAndContinue
            };
            viewModel.HelloLuluOnboarding.PropertyChanged += (_, args) => {
                if (args.PropertyName == nameof(HelloLuluOnboardingViewModel.PortraitSource)) {
                    UpdateHelloLuluPortrait();
                }
            };
            UpdateHelloLuluPortrait();

            if (initializeRuntime) {
                viewModel.NewProject();
            }
            viewModel.AddTempoChangeCmd = ReactiveCommand.Create<int>(tick => AddTempoChange(tick));
            viewModel.DelTempoChangeCmd = ReactiveCommand.Create<int>(tick => DelTempoChange(tick));
            viewModel.AddTimeSigChangeCmd = ReactiveCommand.Create<int>(bar => AddTimeSigChange(bar));
            viewModel.DelTimeSigChangeCmd = ReactiveCommand.Create<int>(bar => DelTimeSigChange(bar));

            timer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(15),
                DispatcherPriority.Normal,
                (sender, args) => PlaybackManager.Inst.UpdatePlayPos());
            if (initializeRuntime) {
                timer.Start();
            }

            autosaveTimer = new DispatcherTimer(
                TimeSpan.FromSeconds(30),
                DispatcherPriority.Normal,
                (sender, args) => DocManager.Inst.AutoSave());
            if (initializeRuntime) {
                autosaveTimer.Start();
            }

            helloLuluRevealTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(26),
                DispatcherPriority.Normal,
                (sender, args) => OnHelloLuluRevealTick());

            PartRenameCommand = ReactiveCommand.Create<UPart>(part => RenamePart(part));
            PartGotoFileCommand = ReactiveCommand.Create<UPart>(part => GotoFile(part));
            PartReplaceAudioCommand = ReactiveCommand.Create<UPart>(part => ReplaceAudio(part));
            PartTranscribeCommand = ReactiveCommand.Create<UPart>(part => Transcribe(part));
            PartMergeCommand = ReactiveCommand.Create<UPart>(part => MergePart(part));

            if (initializeRuntime) {
                AddHandler(DragDrop.DropEvent, OnDrop);

                if (Preferences.Default.MainWindowSize.TryGetPosition(out int x, out int y)) {
                    Position = new PixelPoint(x, y);
                }
                WindowState = (WindowState)Preferences.Default.MainWindowSize.State;

                DocManager.Inst.AddSubscriber(this);

                Log.Information("Online update checks are disabled for this LULUvx build.");
                Log.Information("Created main window.");
            }
            this.Cursor = null;
        }

        public void InitProject() {
            viewModel.InitProject();
        }

        protected override void OnOpened(EventArgs e) {
            base.OnOpened(e);
            if (initialOnboardingChecked) {
                return;
            }
            initialOnboardingChecked = true;
            Dispatcher.UIThread.Post(() => {
                if (!viewModel.CanShowHelloLuluOnStartup) {
                    HelloLuluAudioController.Inst.Stop();
                    return;
                }
                ShowHelloLuluOverlay();
            }, DispatcherPriority.Background);
        }

        void ShowHelloLuluOverlay(bool replay = false) {
            viewModel.ShowHelloLuluOverlay(replay);
            StartHelloLuluAudioForCurrentState();
            UpdateHelloLuluRevealTimer();
            TryHandleHelloLuluAutoAdvanceAction();
            Focus();
        }

        void HideHelloLuluOverlay(bool stopAudio = true) {
            helloLuluRevealTimer.Stop();
            InvalidateHelloLuluStage1Run();
            InvalidateHelloLuluStage2Run();
            if (stopAudio) {
                HelloLuluAudioController.Inst.Stop();
            }
            viewModel.HideHelloLuluOverlay();
            Focus();
        }

        void CompleteHelloLuluUseLuluNow(bool recordChoice = true) {
            if (recordChoice) {
                new PersonalSingerSetupService().RecordUseLuluNow();
            }
            HideHelloLuluOverlay();
            viewModel.Page = 1;
        }

        async Task ReplayHelloLuluAsync() {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            if (!DocManager.Inst.ChangesSaved && !await AskIfSaveAndContinue()) {
                return;
            }
            viewModel.NewProject();
            viewModel.Page = 1;
            ShowHelloLuluOverlay(replay: true);
        }

        void OnHelloLuluRevealTick() {
            viewModel.HelloLuluOnboarding.RevealNextCharacter();
            UpdateHelloLuluRevealTimer();
            TryHandleHelloLuluAutoAdvanceAction();
        }

        void UpdateHelloLuluPortrait() {
            var resource = viewModel.HelloLuluOnboarding.PortraitSource;
            if (HelloLuluPortraitImage == null ||
                string.IsNullOrWhiteSpace(resource) ||
                string.Equals(currentHelloLuluPortraitResource, resource, StringComparison.Ordinal)) {
                return;
            }
            try {
                using var stream = AssetLoader.Open(new Uri(resource));
                if (HelloLuluPortraitImage.Source is IDisposable disposable) {
                    disposable.Dispose();
                }
                HelloLuluPortraitImage.Source = new Bitmap(stream);
                currentHelloLuluPortraitResource = resource;
            } catch (Exception ex) {
                Log.Warning(ex, "Failed to load Hello LULU portrait resource {Resource}", resource);
                HelloLuluPortraitImage.Source = null;
                currentHelloLuluPortraitResource = null;
            }
        }

        void UpdateHelloLuluRevealTimer() {
            if (viewModel.HelloLuluOnboarding.IsVisible && viewModel.HelloLuluOnboarding.IsRevealing) {
                if (!helloLuluRevealTimer.IsEnabled) {
                    helloLuluRevealTimer.Start();
                }
            } else if (helloLuluRevealTimer.IsEnabled) {
                helloLuluRevealTimer.Stop();
            }
        }

        void HandleHelloLuluAdvanceInput() {
            var action = viewModel.HelloLuluOnboarding.Advance();
            UpdateHelloLuluRevealTimer();
            HandleHelloLuluAdvanceAction(action);
            TryHandleHelloLuluAutoAdvanceAction();
        }

        void TryHandleHelloLuluAutoAdvanceAction() {
            HandleHelloLuluAdvanceAction(viewModel.HelloLuluOnboarding.ConsumePendingAutoAdvanceAction());
        }

        void HandleHelloLuluAdvanceAction(HelloLuluAdvanceAction action) {
            switch (action) {
                case HelloLuluAdvanceAction.CompleteMaybeLater:
                    CompleteHelloLuluUseLuluNow();
                    break;
                case HelloLuluAdvanceAction.CompleteOnboarding:
                    CompleteHelloLuluOnboarding();
                    break;
                case HelloLuluAdvanceAction.StartStage1:
                    InvalidateHelloLuluStage2Run();
                    _ = RunHelloLuluStage1Async();
                    break;
                case HelloLuluAdvanceAction.RevealStage1Demo:
                    InvalidateHelloLuluStage1Run();
                    RevealHelloLuluStage1Demo();
                    break;
                case HelloLuluAdvanceAction.StartStage2:
                    InvalidateHelloLuluStage1Run();
                    _ = RunHelloLuluStage2Async();
                    break;
            }
        }

        void StartHelloLuluAudioForCurrentState() {
            var session = viewModel.TryLoadHelloLuluSession(viewModel.HelloLuluOnboarding.CurrentSessionId);
            if (viewModel.HelloLuluOnboarding.UsesGeneratedDemoAudio &&
                !string.IsNullOrWhiteSpace(session?.GeneratedDemoMixPath) &&
                File.Exists(session.GeneratedDemoMixPath)) {
                HelloLuluAudioController.Inst.StartGeneratedDemoLoop(session.GeneratedDemoMixPath);
                return;
            }
            HelloLuluAudioController.Inst.StartOnboardingLoop();
        }

        void CompleteHelloLuluOnboarding() {
            try {
                var sessionId = viewModel.HelloLuluOnboarding.CurrentSessionId;
                var session = viewModel.TryLoadHelloLuluSession(sessionId)
                    ?? throw new SingerSetupUserFacingException(
                        "I hit a snag in Stage 2",
                        "I finished your voicebank, but I couldn't place it into the project yet. Your setup is still saved, so you can retry from here.",
                        "The onboarding completion session could not be found.");
                helloLuluProjectHandoffService.ApplySuccessfulSingerSetupResult(session);
                HideHelloLuluOverlay();
                viewModel.Page = 1;
            } catch (Exception ex) {
                InvalidateHelloLuluStage1Run();
                InvalidateHelloLuluStage2Run();
                var session = viewModel.TryLoadHelloLuluSession(viewModel.HelloLuluOnboarding.CurrentSessionId);
                var failureCard = HelloLuluStage2Presentation.CreateFailure(session, ex);
                viewModel.HelloLuluOnboarding.ShowStage2Failure(
                    failureCard.Title,
                    failureCard.Body,
                    failureCard.Details);
                UpdateHelloLuluRevealTimer();
                Focus();
            }
        }

        internal long BeginHelloLuluStage1Run() {
            activeHelloLuluStage1RunId = ++nextHelloLuluStage1RunId;
            return activeHelloLuluStage1RunId;
        }

        internal void InvalidateHelloLuluStage1Run(long? expectedRunId = null) {
            if (!expectedRunId.HasValue || activeHelloLuluStage1RunId == expectedRunId.Value) {
                activeHelloLuluStage1RunId = 0;
            }
        }

        internal long BeginHelloLuluStage2Run() {
            activeHelloLuluStage2RunId = ++nextHelloLuluStage2RunId;
            return activeHelloLuluStage2RunId;
        }

        internal void InvalidateHelloLuluStage2Run(long? expectedRunId = null) {
            if (!expectedRunId.HasValue || activeHelloLuluStage2RunId == expectedRunId.Value) {
                activeHelloLuluStage2RunId = 0;
            }
        }

        internal bool TryApplyHelloLuluStage1Working(long runId, SingerSetupSession? session, SingerSetupProgressInfo? update) {
            if (activeHelloLuluStage1RunId != runId) {
                Log.Debug("Ignoring stale Stage 1 progress for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage1RunId);
                return false;
            }
            var card = HelloLuluStage1Presentation.CreateWorking(session, update);
            return viewModel.HelloLuluOnboarding.ShowStage1Working(
                card.Title,
                card.Body,
                card.Details,
                progressValue: card.ProgressValue,
                isIndeterminate: card.IsProgressIndeterminate);
        }

        internal bool TryApplyHelloLuluStage2Working(long runId, SingerSetupSession? session, SingerSetupProgressInfo? update) {
            if (activeHelloLuluStage2RunId != runId) {
                Log.Debug("Ignoring stale Stage 2 progress for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage2RunId);
                return false;
            }
            var card = HelloLuluStage2Presentation.CreateWorking(session, update);
            return viewModel.HelloLuluOnboarding.ShowStage2Working(
                card.Title,
                card.Body,
                card.Details,
                progressValue: card.ProgressValue,
                isIndeterminate: card.IsProgressIndeterminate);
        }

        async Task RunHelloLuluStage1Async() {
            var sessionId = viewModel.HelloLuluOnboarding.CurrentSessionId;
            if (string.IsNullOrWhiteSpace(sessionId)) {
                viewModel.HelloLuluOnboarding.ShowStage1Failure(
                    "I still need your saved voice sample",
                    "Please save your voice sample before I start Stage 1.",
                    "The current session id is missing.");
                return;
            }

            var runId = BeginHelloLuluStage1Run();
            var session = viewModel.TryLoadHelloLuluSession(sessionId);
            TryApplyHelloLuluStage1Working(runId, session, update: null);
            UpdateHelloLuluRevealTimer();

            try {
                var result = await helloLuluOrchestrator.ContinueStage1Async(
                    sessionId,
                    new PersonalSingerStage1DemoRequest {
                        SessionId = sessionId,
                        ModelPath = session?.TrainedModelPath ?? string.Empty,
                        AcapellaPath = HelloLuluAssetLocator.GetStarstruckAcapellaPath(),
                        InstrumentalPath = HelloLuluAssetLocator.GetStarstruckInstrumentalPath(),
                    },
                    progress: new Progress<SingerSetupProgressInfo>(update => {
                        var latestSession = viewModel.TryLoadHelloLuluSession(sessionId);
                        TryApplyHelloLuluStage1Working(runId, latestSession, update);
                    }));
                if (activeHelloLuluStage1RunId != runId) {
                    Log.Debug("Ignoring stale Stage 1 completion for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage1RunId);
                    return;
                }
                InvalidateHelloLuluStage1Run(runId);
                var readyCard = HelloLuluStage1Presentation.CreateReady(result.Session);
                viewModel.HelloLuluOnboarding.ShowStage1Ready(
                    readyCard.Title,
                    readyCard.Body,
                    readyCard.Details);
            } catch (Exception ex) {
                if (activeHelloLuluStage1RunId != runId) {
                    Log.Debug("Ignoring stale Stage 1 failure for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage1RunId);
                    return;
                }
                InvalidateHelloLuluStage1Run(runId);
                var latestSession = viewModel.TryLoadHelloLuluSession(sessionId);
                var failureCard = HelloLuluStage1Presentation.CreateFailure(latestSession, ex);
                viewModel.HelloLuluOnboarding.ShowStage1Failure(
                    failureCard.Title,
                    failureCard.Body,
                    failureCard.Details);
            }
        }

        async Task RunHelloLuluStage2Async() {
            var sessionId = viewModel.HelloLuluOnboarding.CurrentSessionId;
            if (string.IsNullOrWhiteSpace(sessionId)) {
                viewModel.HelloLuluOnboarding.ShowStage2Failure(
                    "I still need your saved singer setup",
                    "Please save your voice sample before I start Stage 2.",
                    "The current session id is missing.");
                return;
            }

            var runId = BeginHelloLuluStage2Run();
            var session = viewModel.TryLoadHelloLuluSession(sessionId);
            TryApplyHelloLuluStage2Working(runId, session, update: null);
            UpdateHelloLuluRevealTimer();

            try {
                var result = await helloLuluOrchestrator.ContinueAsync(
                    sessionId,
                    progress: new Progress<SingerSetupProgressInfo>(update => {
                        var latestSession = viewModel.TryLoadHelloLuluSession(sessionId);
                        TryApplyHelloLuluStage2Working(runId, latestSession, update);
                    }));
                if (activeHelloLuluStage2RunId != runId) {
                    Log.Debug("Ignoring stale Stage 2 completion for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage2RunId);
                    return;
                }
                InvalidateHelloLuluStage2Run(runId);
                if (result.SingerInstalled) {
                    SingerManager.Inst.SearchAllSingers();
                    DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
                }
                viewModel.HelloLuluOnboarding.ShowStage2CompletionDialogue();
                UpdateHelloLuluRevealTimer();
                Focus();
            } catch (Exception ex) {
                if (activeHelloLuluStage2RunId != runId) {
                    Log.Debug("Ignoring stale Stage 2 failure for run {RunId}; active run is {ActiveRunId}", runId, activeHelloLuluStage2RunId);
                    return;
                }
                InvalidateHelloLuluStage2Run(runId);
                var latestSession = viewModel.TryLoadHelloLuluSession(sessionId);
                var failureCard = HelloLuluStage2Presentation.CreateFailure(latestSession, ex);
                viewModel.HelloLuluOnboarding.ShowStage2Failure(
                    failureCard.Title,
                    failureCard.Body,
                    failureCard.Details);
            }
        }

        void RevealHelloLuluStage1Demo() {
            var session = viewModel.TryLoadHelloLuluSession(viewModel.HelloLuluOnboarding.CurrentSessionId);
            if (!string.IsNullOrWhiteSpace(session?.GeneratedDemoMixPath) &&
                File.Exists(session.GeneratedDemoMixPath)) {
                HelloLuluAudioController.Inst.StartGeneratedDemoLoop(session.GeneratedDemoMixPath);
            }
            viewModel.HelloLuluOnboarding.ShowStage1RevealDialogue();
            UpdateHelloLuluRevealTimer();
            Focus();
        }

        void OnEditTimeSignature(object sender, PointerPressedEventArgs args) {
            var project = DocManager.Inst.Project;
            var timeSig = project.timeSignatures[0];
            var dialog = new TimeSignatureDialog(timeSig.beatPerBar, timeSig.beatUnit);
            dialog.OnOk = (beatPerBar, beatUnit) => {
                viewModel.PlaybackViewModel.SetTimeSignature(beatPerBar, beatUnit);
            };
            dialog.ShowDialog(this);
            // Workaround for https://github.com/AvaloniaUI/Avalonia/issues/3986
            args.Pointer.Capture(null);
        }

        void OnEditBpm(object sender, PointerPressedEventArgs args) {
            var project = DocManager.Inst.Project;
            var dialog = new TypeInDialog();
            dialog.Title = "BPM";
            dialog.SetText(project.tempos[0].bpm.ToString());
            dialog.onFinish = s => {
                if (double.TryParse(s, out double bpm)) {
                    viewModel.PlaybackViewModel.SetBpm(bpm);
                }
            };
            dialog.ShowDialog(this);
            // Workaround for https://github.com/AvaloniaUI/Avalonia/issues/3986
            args.Pointer.Capture(null);
        }

        private void AddTempoChange(int tick) {
            var project = DocManager.Inst.Project;
            var dialog = new TypeInDialog {
                Title = "BPM"
            };
            dialog.SetText(project.tempos[0].bpm.ToString());
            dialog.onFinish = s => {
                if (double.TryParse(s, out double bpm)) {
                    DocManager.Inst.StartUndoGroup("command.project.tempo");
                    DocManager.Inst.ExecuteCmd(new AddTempoChangeCommand(
                        project, tick, bpm));
                    DocManager.Inst.EndUndoGroup();
                }
            };
            dialog.ShowDialog(this);
        }

        private void DelTempoChange(int tick) {
            var project = DocManager.Inst.Project;
            DocManager.Inst.StartUndoGroup("command.project.tempo");
            DocManager.Inst.ExecuteCmd(new DelTempoChangeCommand(project, tick));
            DocManager.Inst.EndUndoGroup();
        }

        void OnMenuRemapTimeaxis(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var dialog = new TypeInDialog {
                Title = ThemeManager.GetString("menu.project.remaptimeaxis")
            };
            dialog.Height = 200;
            dialog.SetPrompt(ThemeManager.GetString("dialogs.remaptimeaxis.message"));
            dialog.SetText(project.tempos[0].bpm.ToString());
            dialog.onFinish = s => {
                try {
                    if (double.TryParse(s, out double bpm)) {
                        DocManager.Inst.StartUndoGroup("command.project.tempo");
                        var oldTimeAxis = project.timeAxis.Clone();
                        DocManager.Inst.ExecuteCmd(new BpmCommand(
                            project, bpm));
                        foreach (var tempo in project.tempos.Skip(1)) {
                            DocManager.Inst.ExecuteCmd(new DelTempoChangeCommand(
                                project, tempo.position));
                        }
                        viewModel.RemapTimeAxis(oldTimeAxis, project.timeAxis.Clone());
                        DocManager.Inst.EndUndoGroup();
                    }
                } catch (Exception e) {
                    Log.Error(e, "Failed to open project location");
                    MessageBox.ShowError(this, new MessageCustomizableException("Failed to open project location", "<translate:errors.failed.openlocation>: project location", e));
                }
            };
            dialog.ShowDialog(this);
        }

        private void AddTimeSigChange(int bar) {
            var project = DocManager.Inst.Project;
            var timeSig = project.timeAxis.TimeSignatureAtBar(bar);
            var dialog = new TimeSignatureDialog(timeSig.beatPerBar, timeSig.beatUnit);
            dialog.OnOk = (beatPerBar, beatUnit) => {
                DocManager.Inst.StartUndoGroup("command.project.timesignature");
                DocManager.Inst.ExecuteCmd(new AddTimeSigCommand(
                    project, bar, dialog.BeatPerBar, dialog.BeatUnit));
                DocManager.Inst.EndUndoGroup();
            };
            dialog.ShowDialog(this);
        }

        private void DelTimeSigChange(int bar) {
            var project = DocManager.Inst.Project;
            DocManager.Inst.StartUndoGroup("command.project.timesignature");
            DocManager.Inst.ExecuteCmd(new DelTimeSigCommand(project, bar));
            DocManager.Inst.EndUndoGroup();
        }

        void OnMenuNew(object sender, RoutedEventArgs args) => NewProject();
        async void NewProject() {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            if (!DocManager.Inst.ChangesSaved && !await AskIfSaveAndContinue()) {
                return;
            }
            viewModel.NewProject();
            viewModel.Page = 1;
        }

        void OnMenuOpen(object sender, RoutedEventArgs args) => Open();
        async void Open() {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            if (!DocManager.Inst.ChangesSaved && !await AskIfSaveAndContinue()) {
                return;
            }
            var files = await FilePicker.OpenFilesAboutProject(
                this, "menu.file.open",
                FilePicker.ProjectFiles,
                FilePicker.LULUVX,
                FilePicker.LegacyUSTX,
                FilePicker.VSQX,
                FilePicker.UST,
                FilePicker.MIDI,
                FilePicker.UFDATA,
                FilePicker.MUSICXML);
            if (files == null || files.Length == 0) {
                return;
            }
            try {
                viewModel.OpenProject(files);
                viewModel.Page = 1;
            } catch (Exception e) {
                Log.Error(e, $"Failed to open files {string.Join("\n", files)}");
                _ = await MessageBox.ShowError(this, new MessageCustomizableException($"Failed to open files {string.Join("\n", files)}", $"<translate:errors.failed.openfile>:\n{string.Join("\n", files)}", e));
            }
        }

        async void OnMenuHelloLulu(object sender, RoutedEventArgs args) {
            await ReplayHelloLuluAsync();
        }

        void OnHelloLuluChoosePrimary(object? sender, RoutedEventArgs args) {
            viewModel.HelloLuluOnboarding.ChoosePrimary();
            UpdateHelloLuluRevealTimer();
        }

        void OnHelloLuluChooseMaybeLater(object? sender, RoutedEventArgs args) {
            viewModel.HelloLuluOnboarding.ChooseMaybeLater();
            UpdateHelloLuluRevealTimer();
        }

        void OnHelloLuluBackToChoicePrompt(object? sender, RoutedEventArgs args) {
            viewModel.HelloLuluOnboarding.ReturnToChoicePrompt();
            UpdateHelloLuluRevealTimer();
        }

        async void OnHelloLuluBrowsePortrait(object? sender, RoutedEventArgs args) {
            var path = await FilePicker.OpenFileAboutSinger(
                this,
                "menu.file.open",
                FilePicker.ImageFiles);
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            viewModel.HelloLuluOnboarding.UploadPortraitPath = path;
            RefreshHelloLuluPreviewMessage();
        }

        async void OnHelloLuluBrowseVoiceFile(object? sender, RoutedEventArgs args) {
            var path = await FilePicker.OpenFileAboutSinger(
                this,
                "onboarding.build.source.file.title",
                FilePicker.AudioFiles,
                FilePicker.ZIP);
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            viewModel.HelloLuluOnboarding.UploadVoiceInputPath = path;
            RefreshHelloLuluVoiceInputPreview();
        }

        async void OnHelloLuluBrowseVoiceFolder(object? sender, RoutedEventArgs args) {
            var path = await FilePicker.OpenFolderAboutSinger(this, "onboarding.build.source.folder.title");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            viewModel.HelloLuluOnboarding.UploadVoiceInputPath = path;
            RefreshHelloLuluVoiceInputPreview();
        }

        void OnHelloLuluSubmitUpload(object? sender, RoutedEventArgs args) {
            try {
                var result = viewModel.SaveHelloLuluUpload(
                    viewModel.HelloLuluOnboarding.UploadSingerName,
                    viewModel.HelloLuluOnboarding.UploadPortraitPath,
                    viewModel.HelloLuluOnboarding.UploadVoiceInputPath,
                    string.IsNullOrWhiteSpace(viewModel.HelloLuluOnboarding.CurrentSessionId)
                        ? null
                        : viewModel.HelloLuluOnboarding.CurrentSessionId);
                viewModel.HelloLuluOnboarding.ApplySavedUpload(result);
                UpdateHelloLuluRevealTimer();
                Focus();
            } catch (Exception ex) {
                viewModel.HelloLuluOnboarding.SetUploadFailure(ex.Message);
            }
        }

        void OnHelloLuluStage1Continue(object? sender, RoutedEventArgs args) {
            HandleHelloLuluAdvanceAction(viewModel.HelloLuluOnboarding.ContinueStage1Card());
        }

        void OnHelloLuluStage1Retry(object? sender, RoutedEventArgs args) {
            HandleHelloLuluAdvanceAction(viewModel.HelloLuluOnboarding.RetryStageCard());
        }

        void OnHelloLuluToggleStage1Details(object? sender, RoutedEventArgs args) {
            viewModel.HelloLuluOnboarding.ToggleStage1Details();
        }

        void OnHelloLuluOverlayPointerPressed(object? sender, PointerPressedEventArgs args) {
            if (!viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            if (args.Source is Visual visual && IsHelloLuluInteractiveControl(visual)) {
                return;
            }
            if (viewModel.HelloLuluOnboarding.AllowsGenericAdvance) {
                HandleHelloLuluAdvanceInput();
            }
            args.Handled = true;
        }

        void RefreshHelloLuluVoiceInputPreview() {
            if (string.IsNullOrWhiteSpace(viewModel.HelloLuluOnboarding.UploadVoiceInputPath)) {
                return;
            }
            var validation = viewModel.ValidateHelloLuluVoiceInput(viewModel.HelloLuluOnboarding.UploadVoiceInputPath);
            viewModel.HelloLuluOnboarding.ApplyVoiceInputPreview(validation);
        }

        void RefreshHelloLuluPreviewMessage() {
            if (!string.IsNullOrWhiteSpace(viewModel.HelloLuluOnboarding.UploadVoiceInputPath)) {
                RefreshHelloLuluVoiceInputPreview();
            }
        }

        static bool IsHelloLuluInteractiveControl(Visual visual) {
            return visual is Button or TextBox ||
                visual.GetVisualAncestors().Any(ancestor => ancestor is Button or TextBox);
        }

        void OnMainMenuOpened(object sender, RoutedEventArgs args) {
            viewModel.RefreshOpenRecent();
            viewModel.RefreshTemplates();
            viewModel.RefreshCacheSize();
        }

        void OnMainMenuClosed(object sender, RoutedEventArgs args) {
            Focus(); // Force unfocus menu for key down events.
        }

        void OnMainMenuPointerLeave(object sender, PointerEventArgs args) {
            Focus(); // Force unfocus menu for key down events.
        }

        void OnMenuOpenProjectLocation(object sender, RoutedEventArgs args) {
            var project = DocManager.Inst.Project;
            if (string.IsNullOrEmpty(project.FilePath) || !project.Saved) {
                MessageBox.Show(
                    this,
                    ThemeManager.GetString("dialogs.export.savefirst"),
                    ThemeManager.GetString("errors.caption"),
                    MessageBox.MessageBoxButtons.Ok);
            }
            try {
                var dir = Path.GetDirectoryName(project.FilePath);
                if (dir != null) {
                    externalResourceOpener.OpenFolder(dir);
                } else {
                    Log.Error($"Failed to get project location from {dir}.");
                }
            } catch (Exception e) {
                Log.Error(e, "Failed to open project location.");
                MessageBox.ShowError(this, new MessageCustomizableException("Failed to open project location.", "<translate:errors.failed.openlocation>: project location", e));
            }
        }

        async void OnMenuSave(object sender, RoutedEventArgs args) => await Save();
        public async Task Save() {
            if (!viewModel.ProjectSaved) {
                await SaveAs();
            } else {
                viewModel.SaveProject();
                string message = ThemeManager.GetString("progress.saved");
                message = string.Format(message, DateTime.Now);
                DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, message));
            }
        }

        async void OnMenuSaveAs(object sender, RoutedEventArgs args) => await SaveAs();
        async Task SaveAs() {
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.saveas", FilePicker.LULUVX);
            if (!string.IsNullOrEmpty(file)) {
                viewModel.SaveProject(file);
            }
        }

        void OnMenuSaveTemplate(object sender, RoutedEventArgs args) {
            var project = DocManager.Inst.Project;
            var dialog = new TypeInDialog();
            dialog.Title = ThemeManager.GetString("menu.file.savetemplate");
            dialog.SetText("default");
            dialog.onFinish = file => {
                if (string.IsNullOrEmpty(file)) {
                    return;
                }
                file = Path.GetFileNameWithoutExtension(file);
                file = $"{file}{ProductProjectFiles.PrimaryExtension}";
                file = Path.Combine(PathManager.Inst.TemplatesPath, file);
                Ustx.Save(file, project.CloneAsTemplate());
            };
            dialog.ShowDialog(this);
        }

        async void OnMenuImportTracks(object sender, RoutedEventArgs args) {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            var files = await FilePicker.OpenFilesAboutProject(
                this, "menu.file.importtracks",
                FilePicker.ProjectFiles,
                FilePicker.LULUVX,
                FilePicker.LegacyUSTX,
                FilePicker.VSQX,
                FilePicker.UST,
                FilePicker.MIDI,
                FilePicker.UFDATA,
                FilePicker.MUSICXML);
            if (files == null || files.Length == 0) {
                return;
            }
            try {
                var loadedProjects = Formats.ReadProjects(files);
                if (loadedProjects == null || loadedProjects.Length == 0) {
                    return;
                }
                // Imports tempo for new projects, otherwise asks the user.
                bool importTempo = DocManager.Inst.Project.parts.Count == 0;
                if (!importTempo && loadedProjects[0].tempos.Count > 0) {
                    var tempoString = string.Join("\n",
                        loadedProjects[0].tempos
                            .Select(tempo => $"position: {tempo.position}, tempo: {tempo.bpm}")
                        );
                    // Ask the user
                    var result = await MessageBox.Show(
                        this,
                        ThemeManager.GetString("dialogs.importtracks.importtempo") + "\n" + tempoString,
                        ThemeManager.GetString("dialogs.importtracks.caption"),
                        MessageBox.MessageBoxButtons.YesNo);
                    importTempo = result == MessageBox.MessageBoxResult.Yes;
                }
                viewModel.ImportTracks(loadedProjects, importTempo);
            } catch (Exception e) {
                Log.Error(e, $"Failed to import files");
                _ = await MessageBox.ShowError(this, new MessageCustomizableException("Failed to import files", "<translate:errors.failed.importfiles>", e));
            }
            ValidateTracksVoiceColor();
        }

        async void OnMenuImportAudio(object sender, RoutedEventArgs args) {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            var files = await FilePicker.OpenFilesAboutProject(
                this, "menu.file.importaudio", FilePicker.AudioFiles);
            if (files == null || files.Length == 0) {
                return;
            }
            foreach (var file in files) {
                try {
                    viewModel.ImportAudio(file);
                } catch (Exception e) {
                    Log.Error(e, "Failed to import audio");
                    _ = await MessageBox.ShowError(this, new MessageCustomizableException("Failed to import audio", "<translate:errors.failed.importaudio>", e));
                }
            }
        }

        async void OnMenuExportMixdown(object sender, RoutedEventArgs args) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportmixdown", FilePicker.WAV);
            if (!string.IsNullOrEmpty(file)) {
                await PlaybackManager.Inst.RenderMixdown(project, file);
            }
        }

        async void OnMenuExportWav(object sender, RoutedEventArgs args) {
            var project = DocManager.Inst.Project;
            if (await WarnToSave(project)) {
                var name = Path.GetFileNameWithoutExtension(project.FilePath);
                var path = Path.GetDirectoryName(project.FilePath);
                path = Path.Combine(path!, "Export", $"{name}.wav");
                await PlaybackManager.Inst.RenderToFiles(project, path);
            }
        }

        async void OnMenuExportWavTo(object sender, RoutedEventArgs args) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportwavto", FilePicker.WAV);
            if (!string.IsNullOrEmpty(file)) {
                await PlaybackManager.Inst.RenderToFiles(project, file);
            }
        }

        async void OnMenuExportDsTo(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportds", FilePicker.DS);
            if (!string.IsNullOrEmpty(file)) {
                for (var i = 0; i < project.parts.Count; i++) {
                    var part = project.parts[i];
                    if (part is UVoicePart voicePart) {
                        var savePath = PathManager.Inst.GetPartSavePath(file, voicePart.DisplayName, i)[..^4] + ".ds";
                        DiffSingerScript.SavePart(project, voicePart, savePath);
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, $"{savePath}."));
                    }
                }
            }
        }

        async void OnMenuExportDsV2To(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportds.v2", FilePicker.DS);
            if (!string.IsNullOrEmpty(file)) {
                for (var i = 0; i < project.parts.Count; i++) {
                    var part = project.parts[i];
                    if (part is UVoicePart voicePart) {
                        var savePath = PathManager.Inst.GetPartSavePath(file, voicePart.DisplayName, i)[..^4] + ".ds";
                        DiffSingerScript.SavePart(project, voicePart, savePath, true);
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, $"{savePath}."));
                    }
                }
            }
        }

        async void OnMenuExportDsV2WithoutPitchTo(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportds.v2withoutpitch", FilePicker.DS);
            if (!string.IsNullOrEmpty(file)) {
                for (var i = 0; i < project.parts.Count; i++) {
                    var part = project.parts[i];
                    if (part is UVoicePart voicePart) {
                        var savePath = PathManager.Inst.GetPartSavePath(file, voicePart.DisplayName, i)[..^4] + ".ds";
                        DiffSingerScript.SavePart(project, voicePart, savePath, true, false);
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, $"{savePath}."));
                    }
                }
            }
        }

        async void OnMenuExportUst(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            if (await WarnToSave(project)) {
                var name = Path.GetFileNameWithoutExtension(project.FilePath);
                var path = Path.GetDirectoryName(project.FilePath);
                path = Path.Combine(path!, "Export", $"{name}.ust");
                for (var i = 0; i < project.parts.Count; i++) {
                    var part = project.parts[i];
                    if (part is UVoicePart voicePart) {
                        var savePath = PathManager.Inst.GetPartSavePath(path, voicePart.DisplayName, i);
                        OpenUtau.Classic.Ust.SavePart(project, voicePart, savePath);
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, $"{savePath}."));
                    }
                }
            }
        }

        async void OnMenuExportUstTo(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportustto", FilePicker.UST);
            if (!string.IsNullOrEmpty(file)) {
                for (var i = 0; i < project.parts.Count; i++) {
                    var part = project.parts[i];
                    if (part is UVoicePart voicePart) {
                        var savePath = PathManager.Inst.GetPartSavePath(file, voicePart.DisplayName, i);
                        OpenUtau.Classic.Ust.SavePart(project, voicePart, savePath);
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, $"{savePath}."));
                    }
                }
            }
        }

        async void OnMenuExportMidi(object sender, RoutedEventArgs e) {
            var project = DocManager.Inst.Project;
            var file = await FilePicker.SaveFileAboutProject(
                this, "menu.file.exportmidi", FilePicker.MIDI);
            if (!string.IsNullOrEmpty(file)) {
                MidiWriter.Save(file, project);
            }
        }

        private async Task<bool> WarnToSave(UProject project) {
            if (string.IsNullOrEmpty(project.FilePath)) {
                await MessageBox.Show(
                    this,
                    ThemeManager.GetString("dialogs.export.savefirst"),
                    ThemeManager.GetString("dialogs.export.caption"),
                    MessageBox.MessageBoxButtons.Ok);
                return false;
            }
            return true;
        }

        void OnMenuUndo(object sender, RoutedEventArgs args) => viewModel.Undo();
        void OnMenuRedo(object sender, RoutedEventArgs args) => viewModel.Redo();

        void OnMenuExpressionss(object sender, RoutedEventArgs args) {
            var dialog = new ExpressionsDialog() {
                DataContext = new ExpressionsViewModel(),
            };
            dialog.ShowDialog(this);
            if (dialog.Position.Y < 0) {
                dialog.Position = dialog.Position.WithY(0);
            }
        }

        async void OnMenuInstallWavtoolResampler(object sender, RoutedEventArgs args) {
            var filter = OS.IsWindows()
                ? new[] { FilePicker.EXE }
                : new[] { FilePicker.EXE, FilePicker.UnixExecutable };

            var file = await FilePicker.OpenFile(
                this, "menu.tools.dependency.install", filter);
            if (file == null) {
                return;
            }

            if (file.EndsWith(".exe")) {
                var setup = new ExeSetupDialog() {
                    DataContext = new ExeSetupViewModel(file)
                };
                _ = setup.ShowDialog(this);
                if (setup.Position.Y < 0) {
                    setup.Position = setup.Position.WithY(0);
                }
            }
        }

        void OnMenuPreferences(object sender, RoutedEventArgs args) {
            PreferencesViewModel dataContext;
            try {
                dataContext = new PreferencesViewModel();
            } catch (Exception e) {
                Log.Error(e, "Failed to load prefs. Initialize it.");
                MessageBox.ShowError(this, new MessageCustomizableException("Failed to load prefs. Initialize it.", "<translate:errors.failed.loadprefs>", e));
                Preferences.Reset();
                dataContext = new PreferencesViewModel();
            }
            var dialog = new PreferencesDialog() {
                DataContext = dataContext
            };
            dialog.ShowDialog(this);
            if (dialog.Position.Y < 0) {
                dialog.Position = dialog.Position.WithY(0);
            }
        }

        void OnMenuFullScreen(object sender, RoutedEventArgs args) {
            this.WindowState = this.WindowState == WindowState.FullScreen
                ? WindowState.Normal
                : WindowState.FullScreen;
        }

        void OnMenuClearCache(object sender, RoutedEventArgs args) {
            Task.Run(() => {
                DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, ThemeManager.GetString("progress.clearingcache")));
                PathManager.Inst.ClearCache();
                DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, ThemeManager.GetString("progress.cachecleared")));
            });
        }

        void OnMenuDebugWindow(object sender, RoutedEventArgs args) {
            var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop == null) {
                return;
            }
            var window = desktop.Windows.FirstOrDefault(w => w is DebugWindow);
            if (window == null) {
                window = new DebugWindow();
            }
            window.Show();
        }

        void OnMenuPhoneticAssistant(object sender, RoutedEventArgs args) {
            var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop == null) {
                return;
            }
            var window = desktop.Windows.FirstOrDefault(w => w is PhoneticAssistant);
            if (window == null) {
                window = new PhoneticAssistant();
            }
            window.Show();
        }

        async void OnMenuCheckUpdate(object sender, RoutedEventArgs args) {
            await ShowOnlineFeatureUnavailable();
        }

        void OnMenuLogsLocation(object sender, RoutedEventArgs args) {
            try {
                externalResourceOpener.OpenFolder(PathManager.Inst.LogsPath);
            } catch (Exception e) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
            }
        }

        async void OnMenuReportIssue(object sender, RoutedEventArgs args) {
            await ShowOnlineFeatureUnavailable();
        }

        async void OnMenuWiki(object sender, RoutedEventArgs args) {
            try {
                var quickStart = Path.Combine(PathManager.Inst.RootPath, "Docs", "QuickStart.txt");
                if (!File.Exists(quickStart)) {
                    await ShowOnlineFeatureUnavailable();
                    return;
                }
                Process.Start(new ProcessStartInfo(quickStart) {
                    UseShellExecute = true,
                });
            } catch (Exception e) {
                Log.Error(e, "Failed to open quick start");
                _ = MessageBox.ShowError(this, new MessageCustomizableException("Failed to open quick start", "<translate:errors.failed.openfile>: quick start", e));
            }
        }

        void OnMenuLayoutReset(object sender, RoutedEventArgs args) {
            WindowState = WindowState.Normal;
            Position = new PixelPoint(0, 0);
            Width = 1024;
            Height = 576;
            if (pianoRollWindow != null) {
                pianoRollWindow.Position = new PixelPoint(100, 100);
                pianoRollWindow.Width = 1024;
                pianoRollWindow.Height = 576;
            }
        }

        void OnMenuLayoutVSplit11(object sender, RoutedEventArgs args) => LayoutSplit(null, 1.0 / 2);
        void OnMenuLayoutVSplit12(object sender, RoutedEventArgs args) => LayoutSplit(null, 1.0 / 3);
        void OnMenuLayoutVSplit13(object sender, RoutedEventArgs args) => LayoutSplit(null, 1.0 / 4);
        void OnMenuLayoutHSplit11(object sender, RoutedEventArgs args) => LayoutSplit(1.0 / 2, null);
        void OnMenuLayoutHSplit12(object sender, RoutedEventArgs args) => LayoutSplit(1.0 / 3, null);
        void OnMenuLayoutHSplit13(object sender, RoutedEventArgs args) => LayoutSplit(1.0 / 4, null);

        private void LayoutSplit(double? x, double? y) {
            var mainScreen = Screens.Primary != null ? Screens.Primary : Screens.All[0];
            if (mainScreen == null) {
                return;
            }
            var wa = mainScreen.WorkingArea;
            WindowState = WindowState.Normal;
            double titleBarHeight = 20;
            if (FrameSize != null) {
                double borderThickness = (FrameSize!.Value.Width - ClientSize.Width) / 2;
                titleBarHeight = FrameSize!.Value.Height - ClientSize.Height - borderThickness;
            }
            Position = new PixelPoint(0, 0);
            Width = x != null ? wa.Size.Width * x.Value : wa.Size.Width;
            Height = (y != null ? wa.Size.Height * y.Value : wa.Size.Height) - titleBarHeight;
            if (pianoRollWindow != null) {
                pianoRollWindow.Position = new PixelPoint(x != null ? (int)Width : 0, y != null ? (int)(Height + (OS.IsMacOS() ? 25 : titleBarHeight)) : 0);
                pianoRollWindow.Width = x != null ? wa.Size.Width - Width : wa.Size.Width;
                pianoRollWindow.Height = (y != null ? wa.Size.Height - (Height + titleBarHeight) : wa.Size.Height) - titleBarHeight;
            }
        }

        void OnKeyDown(object sender, KeyEventArgs args) {
            if (viewModel.IsOnboardingBlockingEditor) {
                if (args.KeyModifiers == KeyModifiers.Alt && args.Key == Key.F4) {
                    args.Handled = true;
                    (Application.Current?.ApplicationLifetime as IControlledApplicationLifetime)?.Shutdown();
                } else if (FocusManager?.GetFocusedElement() is TextBox) {
                    args.Handled = false;
                } else {
                    args.Handled = true;
                    if (!viewModel.HelloLuluOnboarding.AllowsGenericAdvance) {
                        return;
                    }
                    HandleHelloLuluAdvanceInput();
                }
                return;
            }
            if (PianoRollContainer.IsKeyboardFocusWithin) {
                args.Handled = false;
                return;
            }

            var tracksVm = viewModel.TracksViewModel;

            if (args.KeyModifiers == KeyModifiers.None) {
                args.Handled = true;
                switch (args.Key) {
                    case Key.Delete: viewModel.TracksViewModel.DeleteSelectedParts(); break;
                    case Key.Space: PlayOrPause(); break;
                    case Key.Home: viewModel.PlaybackViewModel.MovePlayPos(0); break;
                    case Key.End:
                        if (viewModel.TracksViewModel.Parts.Count > 0) {
                            int endTick = viewModel.TracksViewModel.Parts.Max(part => part.End);
                            viewModel.PlaybackViewModel.MovePlayPos(endTick);
                        }
                        break;
                    case Key.F11:
                        OnMenuFullScreen(this, new RoutedEventArgs());
                        break;
                    default:
                        args.Handled = false;
                        break;
                }
            } else if (args.KeyModifiers == KeyModifiers.Alt) {
                args.Handled = true;
                switch (args.Key) {
                    case Key.F4:
                        (Application.Current?.ApplicationLifetime as IControlledApplicationLifetime)?.Shutdown();
                        break;
                    default:
                        args.Handled = false;
                        break;
                }
            } else if (args.KeyModifiers == cmdKey) {
                args.Handled = true;
                switch (args.Key) {
                    case Key.A: viewModel.TracksViewModel.SelectAllParts(); break;
                    case Key.N: NewProject(); break;
                    case Key.O: Open(); break;
                    case Key.S: _ = Save(); break;
                    case Key.Z: viewModel.Undo(); break;
                    case Key.Y: viewModel.Redo(); break;
                    case Key.C: tracksVm.CopyParts(); break;
                    case Key.X: tracksVm.CutParts(); break;
                    case Key.V: tracksVm.PasteParts(); break;
                    default:
                        args.Handled = false;
                        break;
                }
            } else if (args.KeyModifiers == KeyModifiers.Shift) {
                args.Handled = true;
                switch (args.Key) {
                    // solo
                    case Key.S:
                        if (viewModel.TracksViewModel.SelectedParts.Count > 0) {
                            var part = viewModel.TracksViewModel.SelectedParts.First();
                            var track = DocManager.Inst.Project.tracks[part.trackNo];
                            MessageBus.Current.SendMessage(new TracksSoloEvent(part.trackNo, !track.Solo, false));
                        }
                        break;
                    // mute
                    case Key.M:
                        if (viewModel.TracksViewModel.SelectedParts.Count > 0) {
                            var part = viewModel.TracksViewModel.SelectedParts.First();
                            MessageBus.Current.SendMessage(new TracksMuteEvent(part.trackNo, false));
                        }
                        break;
                    default:
                        args.Handled = false;
                        break;
                }
            } else if (args.KeyModifiers == (cmdKey | KeyModifiers.Shift)) {
                args.Handled = true;
                switch (args.Key) {
                    case Key.Z: viewModel.Redo(); break;
                    case Key.S: _ = SaveAs(); break;
                    default:
                        args.Handled = false;
                        break;
                }
            }
        }

        void OnPointerPressed(object? sender, PointerPressedEventArgs args) {
            if (!PianoRollContainer.IsPointerOver && !args.Handled && args.ClickCount == 1) {
                this.Focus();
            }
        }

        async void OnDrop(object? sender, DragEventArgs args) {
            if (viewModel.IsOnboardingBlockingEditor) {
                args.Handled = true;
                return;
            }
            string[] ProjectExts = { ProductProjectFiles.PrimaryExtension, ProductProjectFiles.LegacyExtension, ".ust", ".vsqx", ".ufdata", ".musicxml", ".mid", ".midi" };
            string[] AudioExts = { ".mp3", ".wav", ".ogg", ".flac" };
            string[] SupportedExts = ProjectExts
                .Concat(AudioExts)
                .Append(".exe")
                .ToArray();
            var files = args.Data?.GetFiles()?.Where(i => i != null).Select(i => i.Path.LocalPath).ToArray() ?? new string[] { };
            if (files.Length == 0) {
                return;
            }
            var supportedFiles = files.Where(file => SupportedExts.Contains(Path.GetExtension(file).ToLower())).ToArray();
            if (supportedFiles.Length == 0) {
                _ = await MessageBox.Show(
                    this,
                    ThemeManager.GetString("dialogs.unsupportedfile.message") + Path.GetExtension(files[0]),
                    ThemeManager.GetString("dialogs.unsupportedfile.caption"),
                    MessageBox.MessageBoxButtons.Ok);
                return;
            }
            string FirstExt = Path.GetExtension(supportedFiles[0]).ToLower();
            //If multiple project/audio files are dropped, open/import them all.
            if (ProjectExts.Contains(FirstExt) || AudioExts.Contains(FirstExt)) {
                var projectFiles = supportedFiles.Where(file => ProjectExts.Contains(Path.GetExtension(file).ToLower())).ToArray();
                viewModel.Page = 1;
                if (projectFiles.Length > 0) {
                    try {
                        var loadedProjects = Formats.ReadProjects(projectFiles);
                        // Imports tempo for new projects, otherwise asks the user.
                        bool importTempo = DocManager.Inst.Project.parts.Count == 0;
                        if (!importTempo && loadedProjects[0].tempos.Count > 0) {
                            var tempoString = string.Join("\n",
                                loadedProjects[0].tempos
                                    .Select(tempo => $"position: {tempo.position}, tempo: {tempo.bpm}")
                                );
                            // Ask the user
                            var result = await MessageBox.Show(
                                this,
                                ThemeManager.GetString("dialogs.importtracks.importtempo") + "\n" + tempoString,
                                ThemeManager.GetString("dialogs.importtracks.caption"),
                                MessageBox.MessageBoxButtons.YesNo);
                            importTempo = result == MessageBox.MessageBoxResult.Yes;
                        }
                        viewModel.ImportTracks(loadedProjects, importTempo);
                    } catch (Exception e) {
                        Log.Error(e, "Failed to import project");
                        _ = await MessageBox.ShowError(this, new MessageCustomizableException("Failed to import files", "<translate:errors.failed.importfiles>", e));
                    }
                }
                var audioFiles = supportedFiles.Where(file => AudioExts.Contains(Path.GetExtension(file).ToLower())).ToArray();
                foreach (var audioFile in audioFiles) {
                    try {
                        viewModel.ImportAudio(audioFile);
                    } catch (Exception e) {
                        Log.Error(e, "Failed to import audio");
                        _ = await MessageBox.ShowError(this, new MessageCustomizableException("Failed to import audio", "<translate:errors.failed.importaudio>", e));
                    }
                }
                return;
            }
            // Otherwise, only one installer file is handled at a time.
            string file = supportedFiles[0];
            var ext = Path.GetExtension(file).ToLower();
            if (ext == ".exe") {
                var setup = new ExeSetupDialog() {
                    DataContext = new ExeSetupViewModel(file)
                };
                _ = setup.ShowDialog(this);
                if (setup.Position.Y < 0) {
                    setup.Position = setup.Position.WithY(0);
                }
            }
        }

        void OnPlayOrPause(object sender, RoutedEventArgs args) {
            PlayOrPause();
        }

        void PlayOrPause() {
            if (viewModel.IsOnboardingBlockingEditor) {
                return;
            }
            viewModel.PlaybackViewModel.PlayOrPause();
        }

        public void HScrollPointerWheelChanged(object sender, PointerWheelEventArgs args) {
            var scrollbar = (ScrollBar)sender;
            scrollbar.Value = Math.Max(scrollbar.Minimum, Math.Min(scrollbar.Maximum, scrollbar.Value - scrollbar.SmallChange * args.Delta.Y));
        }

        public void VScrollPointerWheelChanged(object sender, PointerWheelEventArgs args) {
            var scrollbar = (ScrollBar)sender;
            scrollbar.Value = Math.Max(scrollbar.Minimum, Math.Min(scrollbar.Maximum, scrollbar.Value - scrollbar.SmallChange * args.Delta.Y));
        }

        public void TimelinePointerWheelChanged(object sender, PointerWheelEventArgs args) {
            var control = (Control)sender;
            var position = args.GetCurrentPoint((Visual)sender).Position;
            var size = control.Bounds.Size;
            position = position.WithX(position.X / size.Width).WithY(position.Y / size.Height);
            viewModel.TracksViewModel.OnXZoomed(position, 0.1 * args.Delta.Y);
        }

        public void ViewScalerPointerWheelChanged(object sender, PointerWheelEventArgs args) {
            viewModel.TracksViewModel.OnYZoomed(new Point(0, 0.5), 0.1 * args.Delta.Y);
        }

        public void TimelinePointerPressed(object sender, PointerPressedEventArgs args) {
            var control = (Control)sender;
            var point = args.GetCurrentPoint(control);
            if (point.Properties.IsLeftButtonPressed) {
                args.Pointer.Capture(control);
                viewModel.TracksViewModel.PointToLineTick(point.Position, out int left, out int right);
                viewModel.PlaybackViewModel.MovePlayPos(left);
            } else if (point.Properties.IsRightButtonPressed) {
                int tick = viewModel.TracksViewModel.PointToTick(point.Position);
                viewModel.RefreshTimelineContextMenu(tick);
            }
        }

        public void TimelinePointerMoved(object sender, PointerEventArgs args) {
            var control = (Control)sender;
            var point = args.GetCurrentPoint(control);
            if (point.Properties.IsLeftButtonPressed) {
                viewModel.TracksViewModel.PointToLineTick(point.Position, out int left, out int right);
                viewModel.PlaybackViewModel.MovePlayPos(left);
            }
            Cursor = null;
        }

        public void TimelinePointerReleased(object sender, PointerReleasedEventArgs args) {
            args.Pointer.Capture(null);
        }

        public void PartsCanvasPointerPressed(object sender, PointerPressedEventArgs args) {
            var control = (Control)sender;
            var point = args.GetCurrentPoint(control);
            var hitControl = control.InputHitTest(point.Position);
            if (partEditState != null) {
                return;
            }
            if (point.Properties.IsLeftButtonPressed) {
                if (args.KeyModifiers == cmdKey) {
                    partEditState = new PartSelectionEditState(control, viewModel, SelectionBox);
                    Cursor = ViewConstants.cursorCross;
                } else if (hitControl == control) {
                    viewModel.TracksViewModel.DeselectParts();
                    var part = viewModel.TracksViewModel.MaybeAddPart(point.Position);
                    if (part != null) {
                        // Start moving right away
                        partEditState = new PartMoveEditState(control, viewModel, part);
                        Cursor = ViewConstants.cursorSizeAll;
                    }
                } else if (hitControl is PartControl partControl) {
                    bool isVoice = partControl.part is UVoicePart;
                    bool isWave = partControl.part is UWavePart;
                    bool trim = point.Position.X > partControl.Bounds.Right - ViewConstants.ResizeMargin;
                    bool skip = point.Position.X < partControl.Bounds.Left + ViewConstants.ResizeMargin;
                    if (isVoice && trim) {
                        partEditState = new PartResizeEditState(control, viewModel, partControl.part);
                        Cursor = ViewConstants.cursorSizeWE;
                    } else if (isVoice && skip) {
                        partEditState = new PartResizeEditState(control, viewModel, partControl.part, true);
                        Cursor = ViewConstants.cursorSizeWE;
                    } else if (isWave && skip) {
                        // TODO
                    } else if (isWave && trim) {
                        // TODO
                    } else {
                        partEditState = new PartMoveEditState(control, viewModel, partControl.part);
                        Cursor = ViewConstants.cursorSizeAll;
                    }
                }
            } else if (point.Properties.IsRightButtonPressed) {
                if (hitControl is PartControl partControl) {
                    if (!viewModel.TracksViewModel.SelectedParts.Contains(partControl.part)) {
                        viewModel.TracksViewModel.DeselectParts();
                        viewModel.TracksViewModel.SelectPart(partControl.part);
                    }
                    if (PartsContextMenu != null && viewModel.TracksViewModel.SelectedParts.Count > 0) {
                        PartsContextMenu.DataContext = new PartsContextMenuArgs {
                            Part = partControl.part,
                            PartDeleteCommand = viewModel.PartDeleteCommand,
                            PartGotoFileCommand = PartGotoFileCommand,
                            PartReplaceAudioCommand = PartReplaceAudioCommand,
                            PartRenameCommand = PartRenameCommand,
                            PartTranscribeCommand = PartTranscribeCommand,
                            PartMergeCommand = PartMergeCommand,
                        };
                        shouldOpenPartsContextMenu = true;
                    }
                } else {
                    viewModel.TracksViewModel.DeselectParts();
                }
            } else if (point.Properties.IsMiddleButtonPressed) {
                partEditState = new PartPanningState(control, viewModel);
                Cursor = ViewConstants.cursorHand;
            }
            if (partEditState != null) {
                partEditState.Begin(point.Pointer, point.Position);
                partEditState.Update(point.Pointer, point.Position);
            }
        }

        public void PartsCanvasPointerMoved(object sender, PointerEventArgs args) {
            var control = (Control)sender;
            var point = args.GetCurrentPoint(control);
            if (partEditState != null) {
                partEditState.Update(point.Pointer, point.Position);
                return;
            }
            var hitControl = control.InputHitTest(point.Position);
            if (hitControl is PartControl partControl) {
                bool isVoice = partControl.part is UVoicePart;
                bool isWave = partControl.part is UWavePart;
                bool trim = point.Position.X > partControl.Bounds.Right - ViewConstants.ResizeMargin;
                bool skip = point.Position.X < partControl.Bounds.Left + ViewConstants.ResizeMargin;
                if (isVoice && (skip || trim)) {
                    Cursor = ViewConstants.cursorSizeWE;
                } else if (isWave && (skip || trim)) {
                    Cursor = null; // TODO
                } else {
                    Cursor = null;
                }
            } else {
                Cursor = null;
            }
        }

        public void PartsCanvasPointerReleased(object sender, PointerReleasedEventArgs args) {
            if (partEditState != null) {
                if (partEditState.MouseButton != args.InitialPressMouseButton) {
                    return;
                }
                var control = (Control)sender;
                var point = args.GetCurrentPoint(control);
                partEditState.Update(point.Pointer, point.Position);
                partEditState.End(point.Pointer, point.Position);
                partEditState = null;
                Cursor = null;
            }
            if (openPianoRollWindow) {
                pianoRollWindow?.Show();
                pianoRollWindow?.Activate();
                openPianoRollWindow = false;
            }
        }

        public async void PartsCanvasDoubleTapped(object sender, TappedEventArgs args) {
            if (!(sender is Canvas canvas)) {
                return;
            }
            var control = canvas.InputHitTest(args.GetPosition(canvas));
            if (control is PartControl partControl && partControl.part is UVoicePart) {
                if (pianoRoll == null) {
                    LoadingWindow.BeginLoading(this);

                    var model = await Task.Run<PianoRollViewModel>(() => new PianoRollViewModel());

                    // Let's attach when needed to avoid startup slowdowns
                    pianoRoll = new PianoRoll(model) {
                        MainWindow = this
                    };

                    if (Preferences.Default.DetachPianoRoll) {
                        viewModel!.ShowPianoRoll = false;
                        pianoRollWindow = new(pianoRoll);
                        pianoRollWindow.Show();
                    } else {
                        viewModel!.ShowPianoRoll = true;
                        PianoRollContainer.Content = pianoRoll;
                    }

                    await Task.Run(() =>
                        pianoRoll.InitializePianoRollWindowAsync()
                    );
                    LoadingWindow.EndLoading();

                    pianoRoll.ViewModel.PlaybackViewModel = viewModel.PlaybackViewModel;
                }
                // Workaround for new window losing focus.
                if (pianoRollWindow != null) {
                    openPianoRollWindow = true;
                } else {
                    viewModel.ShowPianoRoll = true;
                }
                int tick = viewModel.TracksViewModel.PointToTick(args.GetPosition(canvas));
                DocManager.Inst.ExecuteCmd(new LoadPartNotification(partControl.part, DocManager.Inst.Project, tick));
                pianoRoll.AttachExpressions();
            }
        }

        public void SetPianoRollAttachment() {
            if (pianoRoll == null) {
                return;
            }
            if (Preferences.Default.DetachPianoRoll) {
                pianoRollWindow?.ForceClose();
                pianoRollWindow = null;
                PianoRollContainer.Content = pianoRoll;
                viewModel!.ShowPianoRoll = true;
                Preferences.Default.DetachPianoRoll = false;
            } else {
                PianoRollContainer.Content = null;
                viewModel!.ShowPianoRoll = false;
                if (pianoRollWindow == null) {
                    pianoRollWindow = new(pianoRoll);
                    pianoRollWindow.Show();
                }
                Preferences.Default.DetachPianoRoll = true;
            }
            Preferences.Save();
        }

        public void MainPagePointerWheelChanged(object sender, PointerWheelEventArgs args) {
            var delta = args.Delta;
            if (args.KeyModifiers == KeyModifiers.None || args.KeyModifiers == KeyModifiers.Shift) {
                if (args.KeyModifiers == KeyModifiers.Shift) {
                    delta = new Vector(delta.Y, delta.X);
                }
                if (delta.X != 0) {
                    HScrollBar.Value = Math.Max(HScrollBar.Minimum,
                        Math.Min(HScrollBar.Maximum, HScrollBar.Value - HScrollBar.SmallChange * delta.X));
                }
                if (delta.Y != 0) {
                    VScrollBar.Value = Math.Max(VScrollBar.Minimum,
                        Math.Min(VScrollBar.Maximum, VScrollBar.Value - VScrollBar.SmallChange * delta.Y));
                }
            } else if (args.KeyModifiers == KeyModifiers.Alt) {
                ViewScalerPointerWheelChanged(VScaler, args);
            } else if (args.KeyModifiers == cmdKey) {
                TimelinePointerWheelChanged(TimelineCanvas, args);
            }
            if (partEditState != null) {
                var point = args.GetCurrentPoint(partEditState.control);
                partEditState.Update(point.Pointer, point.Position);
            }
        }

        public void PartsContextMenuOpening(object sender, CancelEventArgs args) {
            if (shouldOpenPartsContextMenu) {
                shouldOpenPartsContextMenu = false;
            } else {
                args.Cancel = true;
            }
        }

        public void PartsContextMenuClosing(object sender, CancelEventArgs args) {
            if (PartsContextMenu != null) {
                PartsContextMenu.DataContext = null;
            }
        }

        void RenamePart(UPart part) {
            var dialog = new TypeInDialog();
            dialog.Title = ThemeManager.GetString("context.part.rename");
            dialog.SetText(part.name);
            dialog.onFinish = name => {
                if (!string.IsNullOrWhiteSpace(name) && name != part.name) {
                    if (!string.IsNullOrWhiteSpace(name) && name != part.name) {
                        DocManager.Inst.StartUndoGroup("command.part.edit");
                        DocManager.Inst.ExecuteCmd(new RenamePartCommand(DocManager.Inst.Project, part, name));
                        DocManager.Inst.EndUndoGroup();
                    }
                }
            };
            dialog.ShowDialog(this);
        }

        void GotoFile(UPart part) {
            //View the location of the audio file in explorer if the part is a wave part
            if (part is UWavePart wavePart) {
                try {
                    externalResourceOpener.RevealFile(wavePart.FilePath);
                } catch (Exception e) {
                    DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
                }
            }
        }

        async void ReplaceAudio(UPart part) {
            var file = await FilePicker.OpenFileAboutProject(
                this, "context.part.replaceaudio", FilePicker.AudioFiles);
            if (file == null) {
                return;
            }
            UWavePart newPart = new UWavePart() {
                FilePath = file,
                trackNo = part.trackNo,
                position = part.position
            };
            newPart.Load(DocManager.Inst.Project);
            DocManager.Inst.StartUndoGroup("command.import.audio");
            DocManager.Inst.ExecuteCmd(new ReplacePartCommand(DocManager.Inst.Project, part, newPart));
            DocManager.Inst.EndUndoGroup();
        }

        async void Transcribe(UPart part) {
            //Convert audio to notes
            if (part is UWavePart wavePart) {
                // Show algorithm selection dialog first
                var transcribeVm = new TranscribeViewModel();
                if (transcribeVm.NoneAvailable) {
                    await MessageBox.Show(this,
                        String.Format(ThemeManager.GetString("dialogs.transcribe.allnotfound"),
                            Game.DownloadUrl),
                        ThemeManager.GetString("dialogs.transcribe.caption"),
                        MessageBox.MessageBoxButtons.Ok);
                    return;
                }
                var transcribeDialog = new TranscribeDialog { DataContext = transcribeVm };
                await transcribeDialog.ShowDialog(this);
                if (!transcribeDialog.Confirmed) {
                    return;
                }

                try {
                    string text = ThemeManager.GetString("context.part.transcribing");
                    var msgbox = MessageBox.ShowModal(this, $"{text} {part.name}", text);
                    var scheduler = TaskScheduler.FromCurrentSynchronizationContext();

                    Task<UVoicePart?> transcribeTask;
                    Func<bool> confirmLongChunk = () => {
                        return Dispatcher.UIThread.InvokeAsync(async () => {
                            var result = await MessageBox.Show(
                                this,
                                ThemeManager.GetString("dialogs.transcribe.longchunk.message"),
                                ThemeManager.GetString("dialogs.transcribe.caption"),
                                MessageBox.MessageBoxButtons.YesNo);
                            return result == MessageBox.MessageBoxResult.Yes;
                        }).GetAwaiter().GetResult();
                    };
                    if (transcribeVm.SelectedAlgorithm == TranscribeAlgorithm.SOME) {
                        transcribeTask = Task.Run(() => {
                            using (var some = new Some()) {
                                return some.Transcribe(DocManager.Inst.Project, wavePart,
                                    null, null,
                                    confirmLongChunk,
                                    (processedS, totalS) => {
                                        msgbox.SetText(string.Format("{0} {1}\n{2}s / {3}s", text, part.name, processedS, totalS));
                                    });
                            }
                        });
                    } else {
                        var gameOptions = transcribeVm.BuildGameOptions();
                        var batchingStrategy = transcribeVm.BuildBatchingStrategy();
                        transcribeTask = Task.Run(() => {
                            using (var game = new Game()) {
                                return game.Transcribe(DocManager.Inst.Project, wavePart,
                                    gameOptions, batchingStrategy,
                                    confirmLongChunk,
                                    (processedS, totalS) => {
                                        msgbox.SetText(string.Format("{0} {1}\n{2}s / {3}s", text, part.name, processedS, totalS));
                                    });
                            }
                        });
                    }

                    _ = transcribeTask.ContinueWith(task => {
                        msgbox?.Close();
                        if (task.IsFaulted) {
                            Log.Error(task.Exception, $"Failed to transcribe part {part.name}");
                            MessageBox.ShowError(this, task.Exception);
                            return;
                        }
                        var voicePart = task.Result;
                        //Add voicePart into project
                        if (voicePart != null) {
                            var project = DocManager.Inst.Project;
                            var track = new UTrack(project);
                            track.TrackNo = project.tracks.Count;
                            voicePart.trackNo = track.TrackNo;
                            DocManager.Inst.StartUndoGroup("command.part.transcribe");
                            DocManager.Inst.ExecuteCmd(new AddTrackCommand(project, track));
                            DocManager.Inst.ExecuteCmd(new AddPartCommand(project, voicePart));
                            DocManager.Inst.EndUndoGroup();
                        }
                    }, scheduler);
                } catch (Exception e) {
                    Log.Error(e, $"Failed to transcribe part {part.name}");
                    _ = MessageBox.ShowError(this, e);
                }
            }
        }

        public void OnWelcomeRecovery(object sender, RoutedEventArgs args) {
            viewModel.OpenProject(new string[] { viewModel.RecoveryPath });
            viewModel.Page = 1;
        }

        void MergePart(UPart part) {
            List<UPart> selectedParts = viewModel.TracksViewModel.SelectedParts;
            if (!selectedParts.All(p => p.trackNo.Equals(part.trackNo))) {
                _ = MessageBox.Show(
                    this,
                    ThemeManager.GetString("dialogs.merge.multitracks"),
                    ThemeManager.GetString("dialogs.merge.caption"),
                    MessageBox.MessageBoxButtons.Ok);
                return;
            }
            if (selectedParts.Count() <= 1) { return; }
            List<UVoicePart> voiceParts = [];
            foreach (UPart p in selectedParts) {
                if (p is UVoicePart vp) {
                    voiceParts.Add(vp);
                } else {
                    return;
                }
            }
            UVoicePart mergedPart = voiceParts.Aggregate((merging, nextup) => {
                string newComment = merging.comment + nextup.comment; // Not sure how comments are used
                var (leftPart, rightPart) = (merging.position < nextup.position) ? (merging, nextup) : (nextup, merging);
                int newPosition = leftPart.position;
                int newDuration = Math.Max(leftPart.End, rightPart.End) - newPosition;
                int deltaPos = rightPart.position - leftPart.position;
                UVoicePart shiftPart = new UVoicePart();
                foreach (var note in rightPart.notes) {
                    UNote shiftNote = note.Clone();
                    shiftNote.position += deltaPos;
                    shiftPart.notes.Add(shiftNote);
                }
                foreach (var curve in rightPart.curves) {
                    UCurve shiftCurve = curve.Clone();
                    for (var i = 0; i < shiftCurve.xs.Count; i++) {
                        shiftCurve.xs[i] += deltaPos;
                    }
                    shiftPart.curves.Add(shiftCurve);
                }
                SortedSet<UNote> newNotes = [.. leftPart.notes, .. shiftPart.notes];
                List<UCurve> newCurves = UCurve.MergeCurves(leftPart.curves, shiftPart.curves);
                return new UVoicePart() {
                    name = part.name,
                    comment = newComment,
                    trackNo = part.trackNo,
                    position = newPosition,
                    notes = newNotes,
                    curves = newCurves,
                    Duration = newDuration,
                };
            });
            ValidateOptions options = new ValidateOptions() {
                SkipTiming = true,
                Part = mergedPart,
                SkipPhoneme = false,
                SkipPhonemizer = false
            };
            mergedPart.Validate(options, DocManager.Inst.Project, DocManager.Inst.Project.tracks[part.trackNo]);
            DocManager.Inst.StartUndoGroup("command.part.edit");
            for (int i = selectedParts.Count - 1; i >= 0; i--) {
                // The index will shift by removing a part on each loop
                // Workaround by removing backwards from the largest index and going down
                DocManager.Inst.ExecuteCmd(new RemovePartCommand(DocManager.Inst.Project, selectedParts[i]));
            }
            DocManager.Inst.ExecuteCmd(new AddPartCommand(DocManager.Inst.Project, mergedPart));
            DocManager.Inst.EndUndoGroup();
        }

        public async void OnWelcomeRecent(object sender, PointerPressedEventArgs args) {
            if (sender is StackPanel panel &&
                panel.DataContext is RecentFileInfo fileInfo) {
                if (!DocManager.Inst.ChangesSaved && !await AskIfSaveAndContinue()) {
                    return;
                }
                viewModel.OpenRecent(fileInfo.PathName);
            }
        }

        public async void OnWelcomeTemplate(object sender, PointerPressedEventArgs args) {
            if (sender is StackPanel panel &&
                panel.DataContext is RecentFileInfo fileInfo) {
                if (!DocManager.Inst.ChangesSaved && !await AskIfSaveAndContinue()) {
                    return;
                }
                viewModel.OpenTemplate(fileInfo.PathName);
            }
        }

        async void ValidateTracksVoiceColor() {
            DocManager.Inst.StartUndoGroup("command.track.remapvc");
            foreach (var track in DocManager.Inst.Project.tracks) {
                if (track.ValidateVoiceColor(out var oldColors, out var newColors)) {
                    await VoiceColorRemappingAsync(track, oldColors, newColors);
                }
            }
            DocManager.Inst.EndUndoGroup();
        }
        async Task VoiceColorRemappingAsync(UTrack track, string[] oldColors, string[] newColors) {
            var parts = DocManager.Inst.Project.parts
                .Where(part => part.trackNo == track.TrackNo && part is UVoicePart)
                .Cast<UVoicePart>()
                .Where(vpart => vpart.notes.Count > 0);
            if (parts.Any()) {
                var dialog = new VoiceColorMappingDialog();
                VoiceColorMappingViewModel vm = new VoiceColorMappingViewModel(oldColors, newColors, track.TrackName);
                dialog.DataContext = vm;
                await dialog.ShowDialog(this);

                if (dialog.Apply) {
                    SetVoiceColorRemapping(track, parts, vm);
                }
            }
        }
        Task<MessageBox.MessageBoxResult> ShowOnlineFeatureUnavailable() {
            return MessageBox.Show(
                this,
                ThemeManager.GetString("dialogs.onlinefeature.message"),
                ThemeManager.GetString("dialogs.onlinefeature.caption"),
                MessageBox.MessageBoxButtons.Ok);
        }
        void VoiceColorRemapping(UTrack track, string[] oldColors, string[] newColors, bool manually = false) {
            var parts = DocManager.Inst.Project.parts
                .Where(part => part.trackNo == track.TrackNo && part is UVoicePart)
                .Cast<UVoicePart>()
                .Where(vpart => vpart.notes.Count > 0);
            if (parts.Any()) {
                var dialog = new VoiceColorMappingDialog();
                VoiceColorMappingViewModel vm = new VoiceColorMappingViewModel(oldColors, newColors, track.TrackName);
                dialog.DataContext = vm;
                dialog.onFinish = () => {
                    DocManager.Inst.StartUndoGroup("command.track.remapvc");
                    SetVoiceColorRemapping(track, parts, vm);
                    DocManager.Inst.EndUndoGroup();
                };
                dialog.ShowDialog(this);
            } else if (manually) {
                MessageBox.Show(this, ThemeManager.GetString("lyrics.nonote"), ThemeManager.GetString("errors.caption"), MessageBox.MessageBoxButtons.Ok);
            }
        }
        void SetVoiceColorRemapping(UTrack track, IEnumerable<UVoicePart> parts, VoiceColorMappingViewModel vm) {
            foreach (var part in parts) {
                foreach (var phoneme in part.phonemes) {
                    var tuple = phoneme.GetExpression(DocManager.Inst.Project, track, Ustx.CLR);
                    if (vm.ColorMappings.Any(m => m.OldIndex == tuple.Item1)) {
                        var mapping = vm.ColorMappings.First(m => m.OldIndex == tuple.Item1);
                        if (mapping.OldIndex != mapping.SelectedIndex) {
                            if (mapping.SelectedIndex == 0) {
                                DocManager.Inst.ExecuteCmd(new SetPhonemeExpressionCommand(DocManager.Inst.Project, track, part, phoneme, Ustx.CLR, null));
                            } else {
                                DocManager.Inst.ExecuteCmd(new SetPhonemeExpressionCommand(DocManager.Inst.Project, track, part, phoneme, Ustx.CLR, mapping.SelectedIndex));
                            }
                        }
                    } else {
                        DocManager.Inst.ExecuteCmd(new SetPhonemeExpressionCommand(DocManager.Inst.Project, track, part, phoneme, Ustx.CLR, null));
                    }
                }
            }
        }

        public void WindowClosing(object? sender, WindowClosingEventArgs e) {
            if (forceClose || DocManager.Inst.ChangesSaved) {
                if (Preferences.Default.ClearCacheOnQuit) {
                    Log.Information("Clearing cache...");
                    PathManager.Inst.ClearCache();
                    Log.Information("Cache cleared.");
                }
                if (WindowState != WindowState.Maximized) {
                    Preferences.Default.MainWindowSize.Set(Width, Height, Position.X, Position.Y, (int)WindowState);
                }
                Preferences.Default.RecoveryPath = string.Empty;
                Preferences.Save();
                return;
            }
            e.Cancel = true;
            AskIfSaveAndContinue().ContinueWith(t => {
                if (!t.Result) {
                    return;
                }
                pianoRollWindow?.Close();
                forceClose = true;
                Close();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private async Task<bool> AskIfSaveAndContinue() {
            var result = await MessageBox.Show(
                this,
                ThemeManager.GetString("dialogs.exitsave.message"),
                ThemeManager.GetString("dialogs.exitsave.caption"),
                MessageBox.MessageBoxButtons.YesNoCancel);
            switch (result) {
                case MessageBox.MessageBoxResult.Yes:
                    await Save();
                    goto case MessageBox.MessageBoxResult.No;
                case MessageBox.MessageBoxResult.No:
                    return true; // Continue.
                default:
                    return false; // Cancel.
            }
        }

        public void OnNext(UCommand cmd, bool isUndo) {
            if (cmd is ErrorMessageNotification notif) {
                switch (notif.e) {
                    case Core.Render.NoResamplerException:
                    case Core.Render.NoWavtoolException:
                        MessageBox.Show(
                           this,
                           ThemeManager.GetString("dialogs.noresampler.message"),
                           ThemeManager.GetString("dialogs.noresampler.caption"),
                           MessageBox.MessageBoxButtons.Ok);
                        break;
                    default:
                        MessageBox.ShowError(this, notif.e, notif.message, true);
                        break;
                }
            } else if (cmd is VoiceColorRemappingNotification voicecolorNotif) {
                if (voicecolorNotif.TrackNo < 0 || DocManager.Inst.Project.tracks.Count <= voicecolorNotif.TrackNo) {
                    // Verify whether remapping is required when the voice color lineup changes
                    ValidateTracksVoiceColor();
                } else {
                    UTrack track = DocManager.Inst.Project.tracks[voicecolorNotif.TrackNo];
                    if (!voicecolorNotif.Validate) {
                        // When the user intentionally invokes remapping
                        if (track.VoiceColorExp.options.Length == 0) {
                            MessageBox.Show(this, ThemeManager.GetString("dialogs.voicecolorremapping.error"), ThemeManager.GetString("errors.caption"), MessageBox.MessageBoxButtons.Ok);
                        } else {
                            VoiceColorRemapping(track, track.VoiceColorNames, track.VoiceColorExp.options, true);
                        }
                    } else if (track.ValidateVoiceColor(out var oldColors, out var newColors)) { // Verify whether remapping is required when the singer is changed
                        VoiceColorRemapping(track, oldColors, newColors);
                    }
                }
            }
        }
    }
}
