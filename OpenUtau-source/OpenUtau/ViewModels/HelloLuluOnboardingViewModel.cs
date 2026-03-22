using System;
using System.IO;
using System.Linq;
using OpenUtau.App.Onboarding;
using OpenUtau.Core.SingerSetup;
using ReactiveUI.Fody.Helpers;
using Serilog;

namespace OpenUtau.App.ViewModels {
    public enum HelloLuluAdvanceAction {
        None,
        CompleteMaybeLater,
        CompleteOnboarding,
        StartStage1,
        RevealStage1Demo,
        StartStage2,
    }

    enum HelloLuluDialogueStep {
        Hidden,
        Intro1,
        Intro2,
        Intro3,
        Intro4Choice,
        MaybeLaterFarewell,
        UploadForm,
        Stage1Intro,
        Stage1ProgressCard,
        Stage1ReadyCard,
        Stage1FailureCard,
        Stage1Reveal,
        Stage2ProgressCard,
        Stage2FailureCard,
        Stage2Completion,
    }

    public sealed class HelloLuluOnboardingViewModel : ViewModelBase {
        const string advanceHint = "Click or press any key";

        HelloLuluDialogueStep step = HelloLuluDialogueStep.Hidden;
        int revealIndex;
        SingerSetupSession? pendingSession;
        HelloLuluAdvanceAction pendingAutoAdvanceAction;

        [Reactive] public bool IsVisible { get; private set; }
        [Reactive] public string PortraitSource { get; private set; } = HelloLuluAssetLocator.GetPortraitResource("lulu1");
        [Reactive] public bool ShowPortrait { get; private set; }
        [Reactive] public string FullDialogueText { get; private set; } = string.Empty;
        [Reactive] public string VisibleDialogueText { get; private set; } = string.Empty;
        [Reactive] public bool ShowDialoguePanel { get; private set; }
        [Reactive] public bool ShowChoiceButtons { get; private set; }
        [Reactive] public bool ShowUploadForm { get; private set; }
        [Reactive] public bool ShowStageCard { get; private set; }
        [Reactive] public string PrimaryChoiceText { get; private set; } = "Yes, please!";
        [Reactive] public string SecondaryChoiceText { get; private set; } = "Maybe later!";
        [Reactive] public bool ShowAdvanceHint { get; private set; }
        [Reactive] public string AdvanceHintText { get; private set; } = advanceHint;
        [Reactive] public bool IsReplay { get; private set; }
        [Reactive] public string CurrentSessionId { get; private set; } = string.Empty;
        [Reactive] public string UploadSingerName { get; set; } = "My Voicebank";
        [Reactive] public string UploadPortraitPath { get; set; } = string.Empty;
        [Reactive] public string UploadVoiceInputPath { get; set; } = string.Empty;
        [Reactive] public bool HasSavedUpload { get; private set; }
        [Reactive] public string UploadLeadText { get; private set; } =
            "Give me your voicebank name, a picture, and your voice recording so I can get started.";
        [Reactive] public string UploadSubmitText { get; private set; } = "Save my voice sample";
        [Reactive] public bool ShowUploadMessage { get; private set; }
        [Reactive] public string UploadMessageTitle { get; private set; } = string.Empty;
        [Reactive] public string UploadMessageText { get; private set; } = string.Empty;
        [Reactive] public bool UploadMessageIsError { get; private set; }
        [Reactive] public string StageCardEyebrow { get; private set; } = "STAGE 1: VOICE MODEL CREATION";
        [Reactive] public string StageCardTitle { get; private set; } = string.Empty;
        [Reactive] public string StageCardBody { get; private set; } = string.Empty;
        [Reactive] public string StageCardStatusLabel { get; private set; } = string.Empty;
        [Reactive] public string StageCardDetailsText { get; private set; } = string.Empty;
        [Reactive] public bool ShowStageCardContinueButton { get; private set; }
        [Reactive] public bool ShowStageCardRetryButton { get; private set; }
        [Reactive] public bool ShowStageCardDetailsButton { get; private set; }
        [Reactive] public bool ShowStageCardDetails { get; private set; }
        [Reactive] public string StageCardDetailsButtonText { get; private set; } = "Show details";
        [Reactive] public bool ShowStageCardProgressBar { get; private set; }
        [Reactive] public bool StageCardProgressIsIndeterminate { get; private set; }
        [Reactive] public double StageCardProgressValue { get; private set; }

        public bool IsRevealing => revealIndex < FullDialogueText.Length;
        public bool UsesGeneratedDemoAudio =>
            step == HelloLuluDialogueStep.Stage1Reveal ||
            step == HelloLuluDialogueStep.Stage2ProgressCard ||
            step == HelloLuluDialogueStep.Stage2FailureCard ||
            step == HelloLuluDialogueStep.Stage2Completion;
        public bool AllowsGenericAdvance =>
            IsVisible &&
            !ShowChoiceButtons &&
            !ShowUploadForm &&
            !ShowStageCard &&
            (!IsAutoAdvanceDialogueStep() || IsRevealing);

        public void Start(bool replay, SingerSetupSession? pendingSession) {
            this.pendingSession = pendingSession;
            IsReplay = replay;
            IsVisible = true;
            PrimaryChoiceText = "Yes, please!";
            SecondaryChoiceText = "Maybe later!";
            AdvanceHintText = advanceHint;
            ApplyPendingSessionDefaults();
            if (TryResumePendingSession()) {
                return;
            }
            SetDialogue(
                HelloLuluDialogueStep.Intro1,
                "lulu1",
                "Hi! I\u2019m LULU! \U0001F49C It's nice to meet you!");
        }

        public void Hide() {
            step = HelloLuluDialogueStep.Hidden;
            IsVisible = false;
            ShowPortrait = false;
            ShowDialoguePanel = false;
            ShowChoiceButtons = false;
            ShowUploadForm = false;
            ShowStageCard = false;
            ShowAdvanceHint = false;
            FullDialogueText = string.Empty;
            VisibleDialogueText = string.Empty;
            revealIndex = 0;
            CurrentSessionId = string.Empty;
            StageCardTitle = string.Empty;
            StageCardBody = string.Empty;
            StageCardStatusLabel = string.Empty;
            StageCardDetailsText = string.Empty;
            ShowStageCardContinueButton = false;
            ShowStageCardRetryButton = false;
            ShowStageCardDetailsButton = false;
            ShowStageCardDetails = false;
            StageCardDetailsButtonText = "Show details";
            ShowStageCardProgressBar = false;
            StageCardProgressIsIndeterminate = false;
            StageCardProgressValue = 0;
            pendingSession = null;
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.None;
        }

        public void RevealNextCharacter() {
            if (!IsVisible || !IsRevealing) {
                return;
            }
            revealIndex++;
            VisibleDialogueText = FullDialogueText[..revealIndex];
            UpdateUiState();
        }

        public HelloLuluAdvanceAction Advance() {
            if (!IsVisible || ShowChoiceButtons || ShowUploadForm) {
                return HelloLuluAdvanceAction.None;
            }
            if (IsRevealing) {
                RevealAll();
                return HelloLuluAdvanceAction.None;
            }
            return step switch {
                HelloLuluDialogueStep.Intro1 => MoveToIntro2(),
                HelloLuluDialogueStep.Intro2 => MoveToIntro3(),
                HelloLuluDialogueStep.Intro3 => MoveToChoicePrompt(),
                HelloLuluDialogueStep.MaybeLaterFarewell => CompleteMaybeLater(),
                HelloLuluDialogueStep.Stage1Reveal => HelloLuluAdvanceAction.StartStage2,
                HelloLuluDialogueStep.Stage2Completion => CompleteOnboarding(),
                _ => HelloLuluAdvanceAction.None,
            };
        }

        public HelloLuluAdvanceAction ConsumePendingAutoAdvanceAction() {
            if (IsRevealing || pendingAutoAdvanceAction == HelloLuluAdvanceAction.None) {
                return HelloLuluAdvanceAction.None;
            }
            var action = pendingAutoAdvanceAction;
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.None;
            return action;
        }

        public void ChoosePrimary() {
            if (!ShowChoiceButtons) {
                return;
            }
            OpenUploadForm();
        }

        public void ChooseMaybeLater() {
            if (!ShowChoiceButtons) {
                return;
            }
            ShowMaybeLaterFarewell();
        }

        public void ReturnToChoicePrompt() {
            if (!ShowUploadForm) {
                return;
            }
            MoveToChoicePrompt();
        }

        public void ApplyVoiceInputPreview(VoiceInputValidationResult validation) {
            if (string.IsNullOrWhiteSpace(UploadVoiceInputPath)) {
                ClearUploadMessage();
                return;
            }
            if (!validation.IsValid) {
                SetUploadMessage("That voice sample won't work yet", validation.ErrorMessage, isError: true);
                return;
            }
            var baseMessage = validation.InputKind == VoiceInputKind.SingleFile
                ? "1 usable audio file found. I'll split this recording into training clips for Stage 1."
                : $"{validation.AudioFileCount} usable audio file(s) found in {validation.InputKind}.";
            if (string.IsNullOrWhiteSpace(validation.WarningMessage)) {
                SetUploadMessage("Voice sample looks good", baseMessage, isError: false);
            } else {
                SetUploadMessage("A quick heads-up", $"{baseMessage} {validation.WarningMessage}", isError: false);
            }
        }

        public void SetUploadFailure(string message) {
            SetUploadMessage("I still need a few things", message, isError: true);
        }

        public void ApplySavedUpload(PersonalSingerSetupStartResult result) {
            pendingSession = result.Session;
            CurrentSessionId = result.Session.SessionId;
            HasSavedUpload = true;
            UploadSingerName = result.Session.SingerName;
            UploadPortraitPath = GetDisplayPortraitPath(result.Session);
            UploadVoiceInputPath = GetDisplayVoiceInputPath(result.Session);
            UpdateUploadCopy();
            SetDialogue(
                HelloLuluDialogueStep.Stage1Intro,
                "lulu1",
                "Ok! \U0001F49C I\u2019m going to make your voice model first! This part can take a little while, so stay with me!");
        }

        public bool ShowStage1Working(
            string title,
            string body,
            string details,
            double progressValue = 0,
            bool isIndeterminate = true) {
            if (!CanShowStage1Working()) {
                Log.Debug("Ignoring stale Stage 1 working update while onboarding is in {Step}", step);
                return false;
            }
            SetStageCard(
                HelloLuluDialogueStep.Stage1ProgressCard,
                "lulu1",
                "STAGE 1: VOICE MODEL CREATION",
                title,
                body,
                "Working",
                details,
                showProgressBar: true,
                progressValue: progressValue,
                isProgressIndeterminate: isIndeterminate);
            return true;
        }

        public void ShowStage1Ready(string title, string body, string details) {
            SetStageCard(
                HelloLuluDialogueStep.Stage1ReadyCard,
                "lulu4",
                "STAGE 1: VOICE MODEL CREATION",
                title,
                body,
                "Ready",
                details,
                showProgressBar: false);
        }

        public void ShowStage1Failure(string title, string body, string details) {
            SetStageCard(
                HelloLuluDialogueStep.Stage1FailureCard,
                "lulu2",
                "STAGE 1: VOICE MODEL CREATION",
                title,
                body,
                "Needs attention",
                details,
                showProgressBar: false);
        }

        public bool ShowStage2Working(
            string title,
            string body,
            string details,
            double progressValue = 0,
            bool isIndeterminate = true) {
            if (!CanShowStage2Working()) {
                Log.Debug("Ignoring stale Stage 2 working update while onboarding is in {Step}", step);
                return false;
            }
            SetStageCard(
                HelloLuluDialogueStep.Stage2ProgressCard,
                "lulu1",
                "STAGE 2: VOICEBANK CREATION",
                title,
                body,
                "Working",
                details,
                showProgressBar: true,
                progressValue: progressValue,
                isProgressIndeterminate: isIndeterminate);
            return true;
        }

        public void ShowStage2Failure(string title, string body, string details) {
            SetStageCard(
                HelloLuluDialogueStep.Stage2FailureCard,
                "lulu2",
                "STAGE 2: VOICEBANK CREATION",
                title,
                body,
                "Needs attention",
                details,
                showProgressBar: false);
        }

        public HelloLuluAdvanceAction ContinueStage1Card() {
            return step == HelloLuluDialogueStep.Stage1ReadyCard
                ? HelloLuluAdvanceAction.RevealStage1Demo
                : HelloLuluAdvanceAction.None;
        }

        public HelloLuluAdvanceAction RetryStageCard() {
            return step switch {
                HelloLuluDialogueStep.Stage1FailureCard => HelloLuluAdvanceAction.StartStage1,
                HelloLuluDialogueStep.Stage2FailureCard => HelloLuluAdvanceAction.StartStage2,
                _ => HelloLuluAdvanceAction.None,
            };
        }

        public void ToggleStage1Details() {
            if (!ShowStageCardDetailsButton) {
                return;
            }
            ShowStageCardDetails = !ShowStageCardDetails;
            StageCardDetailsButtonText = ShowStageCardDetails ? "Hide details" : "Show details";
        }

        public void ShowStage1RevealDialogue() {
            ShowStageCardDetails = false;
            StageCardDetailsButtonText = "Show details";
            SetDialogue(
                HelloLuluDialogueStep.Stage1Reveal,
                "lulu4",
                "Your voice model is ready! Next, I\u2019m going to turn it into your voicebank. But first... here\u2019s your cover of Starstruck!");
        }

        public void ShowStage2CompletionDialogue() {
            ShowStageCardDetails = false;
            StageCardDetailsButtonText = "Show details";
            SetDialogue(
                HelloLuluDialogueStep.Stage2Completion,
                "lulu4",
                "Your voicebank is ready! I can\u2019t wait to hear what you make with it. Until we meet again! \U0001F49C");
        }

        void ApplyPendingSessionDefaults() {
            CurrentSessionId = pendingSession?.SessionId ?? string.Empty;
            UploadSingerName = string.IsNullOrWhiteSpace(pendingSession?.SingerName)
                ? "My Voicebank"
                : pendingSession!.SingerName;
            UploadPortraitPath = GetDisplayPortraitPath(pendingSession);
            UploadVoiceInputPath = GetDisplayVoiceInputPath(pendingSession);
            HasSavedUpload = pendingSession?.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated) == true;
            UpdateUploadCopy();

            if (HasSavedUpload && pendingSession != null) {
                var checkpoint = pendingSession.CompletedCheckpoints
                    .FirstOrDefault(saved => string.Equals(
                        saved.Name,
                        SingerSetupCheckpointNames.VoiceInputValidated,
                        StringComparison.OrdinalIgnoreCase));
                var warningMessage = checkpoint?.Metadata.TryGetValue("warning_message", out var warning)
                    == true
                    ? warning
                    : string.Empty;
                var audioFileCount = checkpoint?.Metadata.TryGetValue("audio_file_count", out var count)
                    == true
                    ? count
                    : "your";
                var message = $"{audioFileCount} usable audio file(s) are already saved for this setup.";
                if (!string.IsNullOrWhiteSpace(warningMessage)) {
                    message = $"{message} {warningMessage}";
                }
                SetUploadMessage("Saved voice sample found", message, isError: false);
            } else {
                ClearUploadMessage();
            }
        }

        void RevealAll() {
            revealIndex = FullDialogueText.Length;
            VisibleDialogueText = FullDialogueText;
            UpdateUiState();
        }

        HelloLuluAdvanceAction MoveToIntro2() {
            SetDialogue(
                HelloLuluDialogueStep.Intro2,
                "lulu2",
                "I can help turn your voice into a voicebank all your own!");
            return HelloLuluAdvanceAction.None;
        }

        HelloLuluAdvanceAction MoveToIntro3() {
            SetDialogue(
                HelloLuluDialogueStep.Intro3,
                "lulu3",
                "Or if you'd like, you can play with my voice here!");
            return HelloLuluAdvanceAction.None;
        }

        HelloLuluAdvanceAction MoveToChoicePrompt() {
            SetDialogue(
                HelloLuluDialogueStep.Intro4Choice,
                "lulu2",
                "Would you like me to help turn your voice into a voicebank?");
            return HelloLuluAdvanceAction.None;
        }

        HelloLuluAdvanceAction CompleteMaybeLater() => HelloLuluAdvanceAction.CompleteMaybeLater;

        HelloLuluAdvanceAction CompleteOnboarding() => HelloLuluAdvanceAction.CompleteOnboarding;

        void ShowMaybeLaterFarewell() {
            SetDialogue(
                HelloLuluDialogueStep.MaybeLaterFarewell,
                "lulu3",
                "Ok! \U0001F49C If you want to do it later, you can always find me under File > Hello LULU! \U0001F49C");
        }

        HelloLuluAdvanceAction OpenUploadForm() {
            step = HelloLuluDialogueStep.UploadForm;
            PortraitSource = HelloLuluAssetLocator.GetPortraitResource("lulu1");
            FullDialogueText = string.Empty;
            VisibleDialogueText = string.Empty;
            revealIndex = 0;
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.None;
            UpdateUploadCopy();
            UpdateUiState();
            return HelloLuluAdvanceAction.None;
        }

        void SetDialogue(HelloLuluDialogueStep nextStep, string portraitKey, string text) {
            step = nextStep;
            PortraitSource = HelloLuluAssetLocator.GetPortraitResource(portraitKey);
            FullDialogueText = text;
            VisibleDialogueText = string.Empty;
            revealIndex = 0;
            pendingAutoAdvanceAction = nextStep switch {
                HelloLuluDialogueStep.Stage1Intro => HelloLuluAdvanceAction.StartStage1,
                _ => HelloLuluAdvanceAction.None,
            };
            UpdateUiState();
        }

        void SetStageCard(
            HelloLuluDialogueStep nextStep,
            string portraitKey,
            string eyebrow,
            string title,
            string body,
            string statusLabel,
            string details,
            bool showProgressBar,
            double progressValue = 0,
            bool isProgressIndeterminate = false) {
            step = nextStep;
            PortraitSource = HelloLuluAssetLocator.GetPortraitResource(portraitKey);
            FullDialogueText = string.Empty;
            VisibleDialogueText = string.Empty;
            revealIndex = 0;
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.None;
            StageCardEyebrow = eyebrow;
            StageCardTitle = title;
            StageCardBody = body;
            StageCardStatusLabel = statusLabel;
            StageCardDetailsText = details;
            ShowStageCardDetails = false;
            StageCardDetailsButtonText = "Show details";
            ShowStageCardProgressBar = showProgressBar;
            StageCardProgressValue = progressValue;
            StageCardProgressIsIndeterminate = isProgressIndeterminate;
            UpdateUiState();
        }

        void UpdateUiState() {
            ShowUploadForm = step == HelloLuluDialogueStep.UploadForm;
            ShowStageCard =
                step == HelloLuluDialogueStep.Stage1ProgressCard ||
                step == HelloLuluDialogueStep.Stage1ReadyCard ||
                step == HelloLuluDialogueStep.Stage1FailureCard ||
                step == HelloLuluDialogueStep.Stage2ProgressCard ||
                step == HelloLuluDialogueStep.Stage2FailureCard;
            ShowDialoguePanel =
                IsVisible &&
                !ShowUploadForm &&
                !ShowStageCard &&
                step != HelloLuluDialogueStep.Hidden;
            ShowPortrait =
                IsVisible &&
                step != HelloLuluDialogueStep.Hidden &&
                step != HelloLuluDialogueStep.UploadForm;
            ShowChoiceButtons =
                step == HelloLuluDialogueStep.Intro4Choice &&
                !IsRevealing;
            ShowStageCardContinueButton = step == HelloLuluDialogueStep.Stage1ReadyCard;
            ShowStageCardRetryButton =
                step == HelloLuluDialogueStep.Stage1FailureCard ||
                step == HelloLuluDialogueStep.Stage2FailureCard;
            ShowStageCardDetailsButton = ShowStageCard && !string.IsNullOrWhiteSpace(StageCardDetailsText);
            ShowAdvanceHint =
                ShowDialoguePanel &&
                !ShowChoiceButtons &&
                !IsRevealing &&
                !IsAutoAdvanceDialogueStep() &&
                step != HelloLuluDialogueStep.Hidden;
        }

        bool IsAutoAdvanceDialogueStep() {
            return step == HelloLuluDialogueStep.Stage1Intro;
        }

        bool TryResumePendingSession() {
            if (pendingSession == null) {
                return false;
            }

            if (string.Equals(pendingSession.OnboardingStage, SingerSetupOnboardingStageNames.Stage1Reveal, StringComparison.OrdinalIgnoreCase)) {
                if (HasGeneratedDemoMix(pendingSession)) {
                    ShowStage1RevealDialogue();
                } else {
                    ResumeStage1Working();
                }
                return true;
            }

            if (string.Equals(pendingSession.OnboardingStage, SingerSetupOnboardingStageNames.Stage2InProgress, StringComparison.OrdinalIgnoreCase)) {
                ResumeStage2Working();
                return true;
            }

            if (string.Equals(pendingSession.OnboardingStage, SingerSetupOnboardingStageNames.Stage1InProgress, StringComparison.OrdinalIgnoreCase)) {
                ResumeStage1Working();
                return true;
            }

            if (HasSavedUpload ||
                string.Equals(pendingSession.OnboardingStage, SingerSetupOnboardingStageNames.VoiceInputSaved, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pendingSession.OnboardingStage, SingerSetupOnboardingStageNames.UploadForm, StringComparison.OrdinalIgnoreCase)) {
                OpenUploadForm();
                return true;
            }

            return false;
        }

        void ResumeStage1Working() {
            var card = HelloLuluStage1Presentation.CreateWorking(pendingSession, progress: null);
            ShowStage1Working(
                card.Title,
                card.Body,
                card.Details,
                progressValue: card.ProgressValue,
                isIndeterminate: card.IsProgressIndeterminate);
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.StartStage1;
        }

        void ResumeStage2Working() {
            var card = HelloLuluStage2Presentation.CreateWorking(pendingSession, progress: null);
            ShowStage2Working(
                card.Title,
                card.Body,
                card.Details,
                progressValue: card.ProgressValue,
                isIndeterminate: card.IsProgressIndeterminate);
            pendingAutoAdvanceAction = HelloLuluAdvanceAction.StartStage2;
        }

        bool CanShowStage1Working() {
            return IsVisible &&
                step != HelloLuluDialogueStep.Stage1ReadyCard &&
                step != HelloLuluDialogueStep.Stage1FailureCard &&
                step != HelloLuluDialogueStep.Stage1Reveal &&
                step != HelloLuluDialogueStep.Stage2ProgressCard &&
                step != HelloLuluDialogueStep.Stage2FailureCard &&
                step != HelloLuluDialogueStep.Stage2Completion;
        }

        bool CanShowStage2Working() {
            return IsVisible &&
                step != HelloLuluDialogueStep.Stage2FailureCard &&
                step != HelloLuluDialogueStep.Stage2Completion;
        }

        static bool HasGeneratedDemoMix(SingerSetupSession session) {
            return !string.IsNullOrWhiteSpace(session.GeneratedDemoMixPath) &&
                File.Exists(session.GeneratedDemoMixPath);
        }

        void UpdateUploadCopy() {
            UploadLeadText = HasSavedUpload
                ? "I kept the voice sample you saved last time. You can continue as-is or swap anything out before we begin."
                : "Give me your voicebank name, a picture, and your voice recording so I can get started. If you only have one recording, I'll split it into training clips for you.";
            UploadSubmitText = HasSavedUpload
                ? "Continue where we left off"
                : "Save my voice sample";
        }

        void ClearUploadMessage() {
            ShowUploadMessage = false;
            UploadMessageTitle = string.Empty;
            UploadMessageText = string.Empty;
            UploadMessageIsError = false;
        }

        void SetUploadMessage(string title, string message, bool isError) {
            UploadMessageTitle = title;
            UploadMessageText = message;
            UploadMessageIsError = isError;
            ShowUploadMessage = true;
        }

        static string GetDisplayPortraitPath(SingerSetupSession? session) {
            if (session == null) {
                return string.Empty;
            }
            return string.IsNullOrWhiteSpace(session.OriginalPortraitPath)
                ? session.PortraitPath
                : session.OriginalPortraitPath;
        }

        static string GetDisplayVoiceInputPath(SingerSetupSession? session) {
            if (session == null) {
                return string.Empty;
            }
            return string.IsNullOrWhiteSpace(session.OriginalSourcePath)
                ? session.SourcePath
                : session.OriginalSourcePath;
        }
    }
}
