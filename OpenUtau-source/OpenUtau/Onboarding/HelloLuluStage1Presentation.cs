using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.SingerSetup;

namespace OpenUtau.App.Onboarding {
    public sealed class HelloLuluStage1CardContent {
        public string Title { get; init; } = string.Empty;
        public string Body { get; init; } = string.Empty;
        public string Details { get; init; } = string.Empty;
        public double ProgressValue { get; init; }
        public bool IsProgressIndeterminate { get; init; }
    }

    public static class HelloLuluStage1Presentation {
        public static HelloLuluStage1CardContent CreateWorking(
            SingerSetupSession? session,
            SingerSetupProgressInfo? progress) {
            var stageKey = string.IsNullOrWhiteSpace(progress?.StageKey)
                ? session?.CurrentCheckpoint
                : progress!.StageKey;
            var details = BuildDetails(session, progress?.Message);
            return stageKey switch {
                SingerSetupProgressStageNames.RuntimeProvisioning => new HelloLuluStage1CardContent {
                    Title = "Preparing my setup tools",
                    Body = "I'm getting the singer setup tools ready on this computer before Stage 1 continues.",
                    Details = details,
                    ProgressValue = 6,
                    IsProgressIndeterminate = true,
                },
                SingerSetupCheckpointNames.DatasetPrepared => new HelloLuluStage1CardContent {
                    Title = "Gathering your voice",
                    Body = "I'm organizing your recordings so I can start learning your voice properly.",
                    Details = details,
                    ProgressValue = 12,
                },
                SingerSetupCheckpointNames.TrainingWorkspacePrepared => new HelloLuluStage1CardContent {
                    Title = "Preparing your training space",
                    Body = "I'm setting up the workspace for the long voice-model step so it can resume safely later.",
                    Details = details,
                    ProgressValue = 22,
                },
                SingerSetupCheckpointNames.DatasetPreprocessed => new HelloLuluStage1CardContent {
                    Title = "Learning your voice",
                    Body = "I'm preparing your clips for training on this computer.",
                    Details = details,
                    ProgressValue = 34,
                },
                SingerSetupCheckpointNames.PitchExtracted => new HelloLuluStage1CardContent {
                    Title = "Learning your voice",
                    Body = "I'm listening for the pitch details that help shape your voice model.",
                    Details = details,
                    ProgressValue = 46,
                },
                SingerSetupCheckpointNames.FeaturesExtracted => new HelloLuluStage1CardContent {
                    Title = "Learning your voice",
                    Body = "I'm extracting the voice details your model needs before training can finish.",
                    Details = details,
                    ProgressValue = 58,
                },
                SingerSetupCheckpointNames.TrainingFileListCreated => new HelloLuluStage1CardContent {
                    Title = "Learning your voice",
                    Body = "I'm organizing the final training plan for your voice model.",
                    Details = details,
                    ProgressValue = 68,
                },
                SingerSetupCheckpointNames.ModelTrained => new HelloLuluStage1CardContent {
                    Title = "Learning your voice",
                    Body = "I'm training your voice model now. This can take a while depending on your computer.",
                    Details = details,
                    ProgressValue = 78,
                    IsProgressIndeterminate = true,
                },
                SingerSetupCheckpointNames.DemoVocalConverted => new HelloLuluStage1CardContent {
                    Title = "Singing Starstruck",
                    Body = "I'm trying your new voice on the song now.",
                    Details = details,
                    ProgressValue = 98,
                    IsProgressIndeterminate = true,
                },
                SingerSetupCheckpointNames.DemoMixCreated => new HelloLuluStage1CardContent {
                    Title = "Finishing your demo",
                    Body = "I'm mixing your Starstruck cover so it's ready to play.",
                    Details = details,
                    ProgressValue = 100,
                },
                _ => new HelloLuluStage1CardContent {
                    Title = "Building your voice model",
                    Body = "I'm working through Stage 1 and saving every safe checkpoint along the way.",
                    Details = details,
                    ProgressValue = 8,
                    IsProgressIndeterminate = true,
                },
            };
        }

        public static HelloLuluStage1CardContent CreateReady(SingerSetupSession session) {
            return new HelloLuluStage1CardContent {
                Title = "Stage 1 is ready",
                Body = "Your voice model is ready, and your Starstruck demo is waiting for you.",
                Details = BuildDetails(
                    session,
                    string.IsNullOrWhiteSpace(session.GeneratedDemoMixPath)
                        ? "The demo mix is saved in your singer setup session."
                        : $"Saved demo: {Path.GetFileName(session.GeneratedDemoMixPath)}"),
            };
        }

        public static HelloLuluStage1CardContent CreateFailure(SingerSetupSession? session, Exception? exception = null) {
            var friendlyException = exception as SingerSetupUserFacingException;
            var error = !string.IsNullOrWhiteSpace(friendlyException?.TechnicalDetails)
                ? friendlyException!.TechnicalDetails
                : !string.IsNullOrWhiteSpace(exception?.Message)
                    ? exception!.Message
                    : session?.LastError ?? string.Empty;
            return new HelloLuluStage1CardContent {
                Title = friendlyException?.UserTitle ?? "I hit a snag in Stage 1",
                Body = friendlyException?.UserBody ?? "I saved the last safe checkpoint I could, so you can retry from there.",
                Details = BuildDetails(session, error),
            };
        }

        static string BuildDetails(SingerSetupSession? session, string? message) {
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(message)) {
                details.Add(message!);
            }
            if (session != null && !string.IsNullOrWhiteSpace(session.CurrentCheckpoint)) {
                details.Add($"Last safe checkpoint: {GetCheckpointLabel(session.CurrentCheckpoint)}.");
            }
            return string.Join(Environment.NewLine + Environment.NewLine, details);
        }

        static string GetCheckpointLabel(string checkpoint) {
            return checkpoint switch {
                SingerSetupCheckpointNames.VoiceInputValidated => "Voice sample saved",
                SingerSetupCheckpointNames.DatasetPrepared => "Voice clips gathered",
                SingerSetupCheckpointNames.TrainingWorkspacePrepared => "Training workspace prepared",
                SingerSetupCheckpointNames.DatasetPreprocessed => "Training clips prepared",
                SingerSetupCheckpointNames.PitchExtracted => "Pitch guidance prepared",
                SingerSetupCheckpointNames.FeaturesExtracted => "Voice features prepared",
                SingerSetupCheckpointNames.TrainingFileListCreated => "Training plan prepared",
                SingerSetupCheckpointNames.ModelTrained => "Voice model trained",
                SingerSetupCheckpointNames.DemoVocalConverted => "Starstruck vocal converted",
                SingerSetupCheckpointNames.DemoMixCreated => "Starstruck demo mixed",
                _ => checkpoint,
            };
        }
    }
}
