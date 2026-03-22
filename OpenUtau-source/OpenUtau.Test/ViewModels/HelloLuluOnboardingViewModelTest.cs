#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.App.Onboarding;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.ViewModels {
    public class HelloLuluOnboardingViewModelTest {
        [Fact]
        public void AdvanceCompletesRevealBeforeMovingToNextDialogue() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.RevealNextCharacter();

            var action = viewModel.Advance();

            Assert.Equal(HelloLuluAdvanceAction.None, action);
            Assert.Equal("Hi! I\u2019m LULU! \U0001F49C It's nice to meet you!", viewModel.VisibleDialogueText);
            Assert.False(viewModel.ShowChoiceButtons);
        }

        [Fact]
        public void ChoicePromptRequiresExplicitChoice() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            RevealAndAdvance(viewModel);
            RevealAndAdvance(viewModel);
            RevealAndAdvance(viewModel);
            RevealAll(viewModel);

            Assert.True(viewModel.ShowChoiceButtons);

            var action = viewModel.Advance();

            Assert.Equal(HelloLuluAdvanceAction.None, action);
            Assert.True(viewModel.ShowChoiceButtons);
        }

        [Fact]
        public void ChoosingPrimaryOpensUploadForm() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            MoveToChoicePrompt(viewModel);
            viewModel.ChoosePrimary();

            Assert.True(viewModel.ShowUploadForm);
            Assert.False(viewModel.ShowPortrait);
            Assert.Equal(string.Empty, viewModel.FullDialogueText);
        }

        [Fact]
        public void SingleFilePreviewExplainsAutomaticClipSplitting() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            MoveToUploadForm(viewModel);
            viewModel.UploadVoiceInputPath = @"D:\audio\input.wav";

            viewModel.ApplyVoiceInputPreview(new VoiceInputValidationResult {
                IsValid = true,
                InputKind = VoiceInputKind.SingleFile,
                SourcePath = viewModel.UploadVoiceInputPath,
                AudioFileCount = 1,
            });

            Assert.Equal("Voice sample looks good", viewModel.UploadMessageTitle);
            Assert.Contains("split this recording into training clips", viewModel.UploadMessageText);
        }

        [Fact]
        public void PortraitStaysVisibleOnDialogueButHidesOnUploadForm() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            Assert.True(viewModel.ShowPortrait);

            MoveToUploadForm(viewModel);

            Assert.False(viewModel.ShowPortrait);

            viewModel.ReturnToChoicePrompt();
            RevealAll(viewModel);

            Assert.True(viewModel.ShowPortrait);
        }

        [Fact]
        public void IntroSequenceUsesUpdatedCopyAndPortraitProgression() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            Assert.Equal(
                HelloLuluAssetLocator.GetPortraitResource("lulu1"),
                viewModel.PortraitSource);
            Assert.Equal("Hi! I\u2019m LULU! \U0001F49C It's nice to meet you!", viewModel.FullDialogueText);

            RevealAndAdvance(viewModel);
            Assert.Equal(
                HelloLuluAssetLocator.GetPortraitResource("lulu2"),
                viewModel.PortraitSource);
            Assert.Equal(
                "I can help turn your voice into a voicebank all your own!",
                viewModel.FullDialogueText);

            RevealAndAdvance(viewModel);
            Assert.Equal(
                HelloLuluAssetLocator.GetPortraitResource("lulu3"),
                viewModel.PortraitSource);
            Assert.Equal(
                "Or if you'd like, you can play with my voice here!",
                viewModel.FullDialogueText);

            RevealAndAdvance(viewModel);
            Assert.Equal(
                HelloLuluAssetLocator.GetPortraitResource("lulu2"),
                viewModel.PortraitSource);
            Assert.Equal(
                "Would you like me to help turn your voice into a voicebank?",
                viewModel.FullDialogueText);
            RevealAll(viewModel);
            Assert.True(viewModel.ShowChoiceButtons);
            Assert.Equal("Yes, please!", viewModel.PrimaryChoiceText);
            Assert.Equal("Maybe later!", viewModel.SecondaryChoiceText);
        }

        [Fact]
        public void ReplayGuidanceOnlyAppearsInFarewellDialogue() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            AssertReplayGuidanceAbsent(viewModel);

            RevealAndAdvance(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            RevealAndAdvance(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            RevealAndAdvance(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            MoveToUploadForm(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            var session = new SingerSetupSession {
                SessionId = "saved-session",
                SingerName = "My Saved Voice",
                OriginalPortraitPath = @"D:\portraits\me.png",
                OriginalSourcePath = @"D:\audio\recording.wav",
            };
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            viewModel.ApplySavedUpload(new PersonalSingerSetupStartResult {
                Session = session,
                Validation = new VoiceInputValidationResult {
                    IsValid = true,
                    InputKind = VoiceInputKind.SingleFile,
                    SourcePath = session.OriginalSourcePath,
                    AudioFileCount = 1,
                },
            });
            RevealAll(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            viewModel.ShowStage1RevealDialogue();
            RevealAll(viewModel);
            AssertReplayGuidanceAbsent(viewModel);

            var farewellViewModel = new HelloLuluOnboardingViewModel();
            farewellViewModel.Start(replay: false, pendingSession: null);
            MoveToChoicePrompt(farewellViewModel);
            farewellViewModel.ChooseMaybeLater();
            RevealAll(farewellViewModel);

            Assert.Contains("File > Hello LULU! \U0001F49C", farewellViewModel.VisibleDialogueText);
        }

        [Fact]
        public void MaybeLaterFarewellUsesUpdatedCopyAndCompletesOnAdvance() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            MoveToChoicePrompt(viewModel);
            viewModel.ChooseMaybeLater();
            RevealAll(viewModel);

            Assert.Equal(
                "Ok! \U0001F49C If you want to do it later, you can always find me under File > Hello LULU! \U0001F49C",
                viewModel.VisibleDialogueText);

            var action = viewModel.Advance();

            Assert.Equal(HelloLuluAdvanceAction.CompleteMaybeLater, action);
            Assert.True(viewModel.IsVisible);
        }

        [Fact]
        public void UploadBackReturnsToChoicePrompt() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            MoveToUploadForm(viewModel);

            Assert.True(viewModel.ShowUploadForm);

            viewModel.ReturnToChoicePrompt();
            RevealAll(viewModel);

            Assert.True(viewModel.ShowChoiceButtons);
            Assert.Equal(
                "Would you like me to help turn your voice into a voicebank?",
                viewModel.VisibleDialogueText);
        }

        [Fact]
        public void PendingSessionPrefillsUploadFormAndUsesContinueCopy() {
            var pendingSession = new SingerSetupSession {
                SessionId = "pending-session",
                SingerName = "My Saved Voice",
                OriginalPortraitPath = @"D:\portraits\me.png",
                OriginalSourcePath = @"D:\audio\recording.wav",
                PortraitPath = @"D:\sessions\portrait\me.png",
                SourcePath = @"D:\sessions\audio\recording.wav",
            };
            pendingSession.MarkCheckpoint(
                SingerSetupCheckpointNames.VoiceInputValidated,
                new Dictionary<string, string> {
                    ["audio_file_count"] = "3",
                    ["warning_message"] = "I found about 4.5 minutes of usable audio, so training quality may be limited.",
                });

            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: true, pendingSession: pendingSession);

            Assert.True(viewModel.ShowUploadForm);
            Assert.Equal("Continue where we left off", viewModel.UploadSubmitText);
            Assert.Equal("My Saved Voice", viewModel.UploadSingerName);
            Assert.Equal(@"D:\portraits\me.png", viewModel.UploadPortraitPath);
            Assert.Equal(@"D:\audio\recording.wav", viewModel.UploadVoiceInputPath);
            Assert.Equal("Saved voice sample found", viewModel.UploadMessageTitle);
        }

        [Fact]
        public void PendingStage1InProgressResumesWorkingCardAndAutoStartsStage1() {
            var pendingSession = new SingerSetupSession {
                SessionId = "stage1-session",
                SingerName = "My Saved Voice",
                OnboardingStage = SingerSetupOnboardingStageNames.Stage1InProgress,
                CurrentCheckpoint = SingerSetupCheckpointNames.TrainingWorkspacePrepared,
            };

            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: pendingSession);

            Assert.True(viewModel.ShowStageCard);
            Assert.Equal("STAGE 1: VOICE MODEL CREATION", viewModel.StageCardEyebrow);
            Assert.Equal(HelloLuluAdvanceAction.StartStage1, viewModel.ConsumePendingAutoAdvanceAction());
        }

        [Fact]
        public void PendingStage1RevealWithDemoMixResumesRevealDialogue() {
            var demoMixPath = Path.GetTempFileName();
            try {
                var pendingSession = new SingerSetupSession {
                    SessionId = "stage1-reveal-session",
                    SingerName = "My Saved Voice",
                    OnboardingStage = SingerSetupOnboardingStageNames.Stage1Reveal,
                    GeneratedDemoMixPath = demoMixPath,
                };

                var viewModel = new HelloLuluOnboardingViewModel();
                viewModel.Start(replay: false, pendingSession: pendingSession);

                Assert.True(viewModel.UsesGeneratedDemoAudio);
                Assert.False(viewModel.ShowStageCard);
                Assert.Equal(HelloLuluAdvanceAction.None, viewModel.ConsumePendingAutoAdvanceAction());

                RevealAll(viewModel);

                Assert.True(viewModel.ShowAdvanceHint);
                Assert.Equal(HelloLuluAdvanceAction.None, viewModel.ConsumePendingAutoAdvanceAction());
                Assert.Equal(HelloLuluAdvanceAction.StartStage2, viewModel.Advance());
            } finally {
                File.Delete(demoMixPath);
            }
        }

        [Fact]
        public void PendingStage1RevealWithoutDemoMixFallsBackToStage1Working() {
            var pendingSession = new SingerSetupSession {
                SessionId = "stage1-reveal-session",
                SingerName = "My Saved Voice",
                OnboardingStage = SingerSetupOnboardingStageNames.Stage1Reveal,
                GeneratedDemoMixPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing-demo.wav"),
                CurrentCheckpoint = SingerSetupCheckpointNames.DemoVocalConverted,
            };

            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: pendingSession);

            Assert.True(viewModel.ShowStageCard);
            Assert.Equal("STAGE 1: VOICE MODEL CREATION", viewModel.StageCardEyebrow);
            Assert.Equal(HelloLuluAdvanceAction.StartStage1, viewModel.ConsumePendingAutoAdvanceAction());
        }

        [Fact]
        public void PendingStage2InProgressResumesWorkingCardAndAutoStartsStage2() {
            var workingDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workingDirectory);
            try {
                var pendingSession = new SingerSetupSession {
                    SessionId = "stage2-session",
                    SingerName = "My Saved Voice",
                    WorkingDirectory = workingDirectory,
                    OnboardingStage = SingerSetupOnboardingStageNames.Stage2InProgress,
                    CurrentCheckpoint = SingerSetupCheckpointNames.FullConversionManifestCreated,
                };
                File.WriteAllText(
                    Path.Combine(workingDirectory, "full-singer-manifest.json"),
                    """
                    [
                      { "RelativePath": "one.wav", "Status": "completed" },
                      { "RelativePath": "two.wav", "Status": "completed" },
                      { "RelativePath": "three.wav", "Status": "pending" },
                      { "RelativePath": "four.wav", "Status": "pending" }
                    ]
                    """);

                var viewModel = new HelloLuluOnboardingViewModel();
                viewModel.Start(replay: false, pendingSession: pendingSession);

                Assert.True(viewModel.ShowStageCard);
                Assert.Equal("STAGE 2: VOICEBANK CREATION", viewModel.StageCardEyebrow);
                Assert.False(viewModel.StageCardProgressIsIndeterminate);
                Assert.Contains("Converted 2 of 4 voice files.", viewModel.StageCardDetailsText);
                Assert.Contains("Current file: three.wav", viewModel.StageCardDetailsText);
                Assert.Equal(HelloLuluAdvanceAction.StartStage2, viewModel.ConsumePendingAutoAdvanceAction());
            } finally {
                if (Directory.Exists(workingDirectory)) {
                    Directory.Delete(workingDirectory, recursive: true);
                }
            }
        }

        [Fact]
        public void SavedUploadTransitionsIntoStage1LeadInAndAutoStartsStage1AfterReveal() {
            var session = new SingerSetupSession {
                SessionId = "saved-session",
                SingerName = "My Saved Voice",
                OriginalPortraitPath = @"D:\portraits\me.png",
                OriginalSourcePath = @"D:\audio\recording.wav",
            };
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            var result = new PersonalSingerSetupStartResult {
                Session = session,
                Validation = new VoiceInputValidationResult {
                    IsValid = true,
                    InputKind = VoiceInputKind.SingleFile,
                    SourcePath = session.OriginalSourcePath,
                    AudioFileCount = 1,
                },
            };

            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            MoveToUploadForm(viewModel);
            viewModel.ApplySavedUpload(result);

            Assert.Equal("saved-session", viewModel.CurrentSessionId);
            Assert.Equal(
                "Ok! \U0001F49C I\u2019m going to make your voice model first! This part can take a little while, so stay with me!",
                viewModel.FullDialogueText);
            Assert.False(viewModel.ShowAdvanceHint);

            var action = viewModel.ConsumePendingAutoAdvanceAction();
            Assert.Equal(HelloLuluAdvanceAction.None, action);

            RevealAll(viewModel);
            Assert.False(viewModel.AllowsGenericAdvance);

            action = viewModel.ConsumePendingAutoAdvanceAction();
            Assert.Equal(HelloLuluAdvanceAction.StartStage1, action);
        }

        [Fact]
        public void Stage1ReadyCardContinuesIntoRevealDialogue() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.ShowStage1Ready(
                "Stage 1 is ready",
                "Your voice model is ready.",
                "Saved demo: Starstruck demo.wav");

            var action = viewModel.ContinueStage1Card();

            Assert.Equal(HelloLuluAdvanceAction.RevealStage1Demo, action);

            viewModel.ShowStage1RevealDialogue();
            RevealAll(viewModel);
            Assert.Equal(
                "Your voice model is ready! Next, I\u2019m going to turn it into your voicebank. But first... here\u2019s your cover of Starstruck!",
                viewModel.VisibleDialogueText);
            Assert.True(viewModel.ShowAdvanceHint);
            Assert.Equal(HelloLuluAdvanceAction.None, viewModel.ConsumePendingAutoAdvanceAction());
            Assert.Equal(HelloLuluAdvanceAction.StartStage2, viewModel.Advance());
        }

        [Fact]
        public void StageWorkingCardsShowProgressWithoutGenericAdvance() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);

            viewModel.ShowStage1Working(
                "Learning your voice",
                "I'm training your voice model now.",
                "Current checkpoint: Model trained.",
                progressValue: 78,
                isIndeterminate: true);

            Assert.True(viewModel.ShowStageCard);
            Assert.True(viewModel.ShowStageCardProgressBar);
            Assert.True(viewModel.StageCardProgressIsIndeterminate);
            Assert.Equal(78, viewModel.StageCardProgressValue);
            Assert.False(viewModel.AllowsGenericAdvance);
            Assert.False(viewModel.ShowAdvanceHint);
        }

        [Fact]
        public void Stage1WorkingUpdatesAreIgnoredAfterStage1ReadyAndReveal() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.ShowStage1Ready(
                "Stage 1 is ready",
                "Your voice model is ready.",
                "Saved demo: Starstruck demo.wav");

            var applied = viewModel.ShowStage1Working(
                "Learning your voice",
                "This should be ignored.",
                "stale");

            Assert.False(applied);
            Assert.Equal("Stage 1 is ready", viewModel.StageCardTitle);

            viewModel.ShowStage1RevealDialogue();
            RevealAll(viewModel);

            applied = viewModel.ShowStage1Working(
                "Learning your voice",
                "This should still be ignored.",
                "stale");

            Assert.False(applied);
            Assert.Contains("Your voice model is ready", viewModel.VisibleDialogueText);
        }

        [Fact]
        public void Stage2WorkingUpdatesAreIgnoredAfterFailureAndCompletion() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.ShowStage2Failure(
                "I hit a snag in Stage 2",
                "I saved the last safe checkpoint.",
                "Singer packaging failed.");

            var applied = viewModel.ShowStage2Working(
                "Building your voicebank",
                "This should be ignored.",
                "stale");

            Assert.False(applied);
            Assert.Equal("I hit a snag in Stage 2", viewModel.StageCardTitle);

            viewModel.ShowStage2CompletionDialogue();
            RevealAll(viewModel);

            applied = viewModel.ShowStage2Working(
                "Building your voicebank",
                "This should still be ignored.",
                "stale");

            Assert.False(applied);
            Assert.Contains("Your voicebank is ready", viewModel.VisibleDialogueText);
        }

        [Fact]
        public void StageFailureCardsOfferRetryAndDetailsToggle() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.ShowStage1Failure(
                "I hit a snag in Stage 1",
                "I saved the last safe checkpoint.",
                "Voice training failed.");

            Assert.True(viewModel.ShowStageCard);
            Assert.True(viewModel.ShowStageCardRetryButton);
            Assert.True(viewModel.ShowStageCardDetailsButton);
            Assert.False(viewModel.ShowStageCardDetails);

            viewModel.ToggleStage1Details();
            Assert.True(viewModel.ShowStageCardDetails);

            var action = viewModel.RetryStageCard();

            Assert.Equal(HelloLuluAdvanceAction.StartStage1, action);

            viewModel.ShowStage2Failure(
                "I hit a snag in Stage 2",
                "I saved the last safe checkpoint.",
                "Singer packaging failed.");

            Assert.True(viewModel.ShowStageCard);
            Assert.True(viewModel.ShowStageCardRetryButton);
            Assert.Equal("STAGE 2: VOICEBANK CREATION", viewModel.StageCardEyebrow);

            action = viewModel.RetryStageCard();

            Assert.Equal(HelloLuluAdvanceAction.StartStage2, action);
        }

        [Fact]
        public void Stage2CompletionDialogueUsesUpdatedCopyAndCompletesOnAdvance() {
            var viewModel = new HelloLuluOnboardingViewModel();
            viewModel.Start(replay: false, pendingSession: null);
            viewModel.ShowStage2CompletionDialogue();
            RevealAll(viewModel);

            Assert.Equal(
                "Your voicebank is ready! I can\u2019t wait to hear what you make with it. Until we meet again! \U0001F49C",
                viewModel.VisibleDialogueText);

            var action = viewModel.Advance();

            Assert.Equal(HelloLuluAdvanceAction.CompleteOnboarding, action);
            Assert.True(viewModel.IsVisible);
        }

        static void MoveToChoicePrompt(HelloLuluOnboardingViewModel viewModel) {
            RevealAndAdvance(viewModel);
            RevealAndAdvance(viewModel);
            RevealAndAdvance(viewModel);
            RevealAll(viewModel);
        }

        static void MoveToUploadForm(HelloLuluOnboardingViewModel viewModel) {
            MoveToChoicePrompt(viewModel);
            viewModel.ChoosePrimary();
        }

        static void RevealAndAdvance(HelloLuluOnboardingViewModel viewModel) {
            RevealAll(viewModel);
            viewModel.Advance();
        }

        static void RevealAll(HelloLuluOnboardingViewModel viewModel) {
            while (viewModel.IsRevealing) {
                viewModel.RevealNextCharacter();
            }
        }

        static void AssertReplayGuidanceAbsent(HelloLuluOnboardingViewModel viewModel) {
            Assert.DoesNotContain("File > Hello LULU! \U0001F49C", viewModel.FullDialogueText);
        }
    }
}
