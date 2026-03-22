#nullable enable
using System;
using System.IO;
using OpenUtau.App.Onboarding;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.App.Onboarding {
    public class HelloLuluStagePresentationTest {
        [Fact]
        public void Stage1FailureUsesFriendlyRuntimeMessagingButKeepsTechnicalDetails() {
            var session = new SingerSetupSession {
                LastError = "RVC training runtime root was not found. Install the bundled runtime or set LULUVX_RVC_ROOT.",
            };
            session.MarkCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
            var exception = new SingerSetupUserFacingException(
                "I couldn't get the singer setup tools ready",
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see what went wrong.",
                session.LastError);

            var card = HelloLuluStage1Presentation.CreateFailure(session, exception);

            Assert.Equal("I couldn't get the singer setup tools ready", card.Title);
            Assert.Equal(
                "Your voice sample is still saved. Please try again, and if it keeps happening, open the saved details so we can see what went wrong.",
                card.Body);
            Assert.Contains("RVC training runtime root was not found.", card.Details);
            Assert.Contains("Last safe checkpoint: Voice clips gathered.", card.Details);
        }

        [Fact]
        public void Stage2WorkingUsesDedicatedRuntimeProvisioningCard() {
            var card = HelloLuluStage2Presentation.CreateWorking(
                session: null,
                progress: new SingerSetupProgressInfo {
                    StageKey = SingerSetupProgressStageNames.RuntimeProvisioning,
                    Message = "I'm getting my singer setup tools ready so I can keep building your voicebank.",
                });

            Assert.Equal("Preparing my setup tools", card.Title);
            Assert.Equal(
                "I'm getting the singer setup tools ready on this computer before Stage 2 continues.",
                card.Body);
            Assert.Contains("keep building your voicebank", card.Details);
            Assert.True(card.IsProgressIndeterminate);
            Assert.Equal(10, card.ProgressValue);
        }

        [Fact]
        public void Stage1WorkingUsesDeterminateProgressForCheckpointStages() {
            var card = HelloLuluStage1Presentation.CreateWorking(
                session: null,
                progress: new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.FeaturesExtracted,
                    Message = "Extracting voice features for your model.",
                });

            Assert.Equal("Learning your voice", card.Title);
            Assert.False(card.IsProgressIndeterminate);
            Assert.Equal(58, card.ProgressValue);
        }

        [Fact]
        public void Stage2WorkingUsesDeterminateProgressForFullConversionBatchUpdates() {
            var card = HelloLuluStage2Presentation.CreateWorking(
                session: null,
                progress: new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.FullSingerConverted,
                    Message = "Building the full version of your singer. Timing depends on your computer.",
                    CompletedUnits = 111,
                    FailedUnits = 3,
                    TotalUnits = 558,
                    CurrentItemLabel = "Power\\sample.wav",
                });

            Assert.Equal("Building your voicebank", card.Title);
            Assert.False(card.IsProgressIndeterminate);
            Assert.InRange(card.ProgressValue, 52.9, 53.1);
            Assert.Contains("Converted 111 of 558 voice files.", card.Details);
            Assert.Contains("Failed 3 voice file(s) so far.", card.Details);
            Assert.Contains("Current file: Power\\sample.wav", card.Details);
        }

        [Fact]
        public void Stage2WorkingCanResumeFromSavedManifestProgress() {
            var workingDirectory = Path.Combine(Path.GetTempPath(), "luluvx-stage2-presentation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workingDirectory);
            try {
                File.WriteAllText(
                    Path.Combine(workingDirectory, "full-singer-manifest.json"),
                    """
                    [
                      { "RelativePath": "A3/a.wav", "Status": "completed" },
                      { "RelativePath": "Power/b.wav", "Status": "completed" },
                      { "RelativePath": "Whisper/c.wav", "Status": "pending" }
                    ]
                    """);
                var session = new SingerSetupSession {
                    WorkingDirectory = workingDirectory,
                    OnboardingStage = SingerSetupOnboardingStageNames.Stage2InProgress,
                    CurrentCheckpoint = SingerSetupCheckpointNames.FullConversionManifestCreated,
                };

                var card = HelloLuluStage2Presentation.CreateWorking(session, progress: null);

                Assert.Equal("Building your voicebank", card.Title);
                Assert.False(card.IsProgressIndeterminate);
                Assert.InRange(card.ProgressValue, 68.6, 68.8);
                Assert.Contains("Converted 2 of 3 voice files.", card.Details);
                Assert.Contains("Current file: Whisper/c.wav", card.Details);
            } finally {
                if (Directory.Exists(workingDirectory)) {
                    Directory.Delete(workingDirectory, recursive: true);
                }
            }
        }
    }
}
