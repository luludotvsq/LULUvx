using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;

namespace OpenUtau.App.Onboarding {
    public static class HelloLuluStage2Presentation {
        public static HelloLuluStage1CardContent CreateWorking(
            SingerSetupSession? session,
            SingerSetupProgressInfo? progress) {
            var stageKey = string.IsNullOrWhiteSpace(progress?.StageKey)
                ? session?.CurrentCheckpoint
                : progress!.StageKey;
            if (TryResolveFullConversionProgress(session, progress, out var fullConversionProgress)) {
                var processedUnits = Math.Min(
                    fullConversionProgress.TotalUnits,
                    fullConversionProgress.CompletedUnits + fullConversionProgress.FailedUnits);
                var progressValue = 46d;
                if (fullConversionProgress.TotalUnits > 0) {
                    progressValue += (double)processedUnits / fullConversionProgress.TotalUnits * 34d;
                }
                return new HelloLuluStage1CardContent {
                    Title = "Building your voicebank",
                    Body = "I'm converting the full set of voice assets into your finished voicebank now.",
                    Details = BuildDetails(session, progress?.Message, fullConversionProgress),
                    ProgressValue = progressValue,
                    IsProgressIndeterminate = false,
                };
            }
            var details = BuildDetails(session, progress?.Message, progressInfo: null);
            return stageKey switch {
                SingerSetupProgressStageNames.RuntimeProvisioning => new HelloLuluStage1CardContent {
                    Title = "Preparing my setup tools",
                    Body = "I'm getting the singer setup tools ready on this computer before Stage 2 continues.",
                    Details = details,
                    ProgressValue = 10,
                    IsProgressIndeterminate = true,
                },
                SingerSetupCheckpointNames.PackageBaseCopied => new HelloLuluStage1CardContent {
                    Title = "Preparing your voicebank",
                    Body = "I'm building the full LULU-style package that your finished voicebank will live in.",
                    Details = details,
                    ProgressValue = 28,
                },
                SingerSetupCheckpointNames.FullConversionManifestCreated => new HelloLuluStage1CardContent {
                    Title = "Planning the full conversion",
                    Body = "I'm saving the full voicebank build plan so this stage can resume safely if needed.",
                    Details = details,
                    ProgressValue = 46,
                },
                SingerSetupCheckpointNames.FullSingerConverted => new HelloLuluStage1CardContent {
                    Title = "Building your voicebank",
                    Body = "I'm converting the full set of voice assets into your finished voicebank now.",
                    Details = details,
                    ProgressValue = 80,
                    IsProgressIndeterminate = true,
                },
                SingerSetupCheckpointNames.SingerRegistered => new HelloLuluStage1CardContent {
                    Title = "Installing your voicebank",
                    Body = "I'm registering your finished singer inside LULUvx.",
                    Details = details,
                    ProgressValue = 100,
                },
                _ => new HelloLuluStage1CardContent {
                    Title = "Building your voicebank",
                    Body = "I'm working through Stage 2 and saving every safe checkpoint along the way.",
                    Details = details,
                    ProgressValue = 16,
                    IsProgressIndeterminate = true,
                },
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
                Title = friendlyException?.UserTitle ?? "I hit a snag in Stage 2",
                Body = friendlyException?.UserBody ?? "I saved the last safe checkpoint I could, so you can retry from there.",
                Details = BuildDetails(session, error),
            };
        }

        static string BuildDetails(
            SingerSetupSession? session,
            string? message,
            FullConversionProgressInfo? progressInfo = null) {
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(message)) {
                details.Add(message!);
            }
            if (progressInfo != null && progressInfo.TotalUnits > 0) {
                details.Add($"Converted {progressInfo.CompletedUnits} of {progressInfo.TotalUnits} voice files.");
                if (progressInfo.FailedUnits > 0) {
                    details.Add($"Failed {progressInfo.FailedUnits} voice file(s) so far.");
                }
                if (!string.IsNullOrWhiteSpace(progressInfo.CurrentItemLabel)) {
                    details.Add($"Current file: {progressInfo.CurrentItemLabel}");
                }
            }
            if (session != null && !string.IsNullOrWhiteSpace(session.CurrentCheckpoint)) {
                details.Add($"Last safe checkpoint: {GetCheckpointLabel(session.CurrentCheckpoint)}.");
            }
            if (session != null && !string.IsNullOrWhiteSpace(session.RegisteredSingerId)) {
                details.Add($"Singer id: {session.RegisteredSingerId}");
            }
            if (session != null && !string.IsNullOrWhiteSpace(session.SingerPackagePath)) {
                details.Add($"Package folder: {Path.GetFileName(session.SingerPackagePath)}");
            }
            return string.Join(Environment.NewLine + Environment.NewLine, details);
        }

        static string GetCheckpointLabel(string checkpoint) {
            return checkpoint switch {
                SingerSetupCheckpointNames.PackageBaseCopied => "Voicebank package prepared",
                SingerSetupCheckpointNames.FullConversionManifestCreated => "Full voicebank plan prepared",
                SingerSetupCheckpointNames.FullSingerConverted => "Full voicebank converted",
                SingerSetupCheckpointNames.SingerRegistered => "Voicebank installed",
                _ => checkpoint,
            };
        }

        static bool TryResolveFullConversionProgress(
            SingerSetupSession? session,
            SingerSetupProgressInfo? progress,
            out FullConversionProgressInfo progressInfo) {
            if (progress?.TotalUnits is > 0 &&
                string.Equals(progress.StageKey, SingerSetupCheckpointNames.FullSingerConverted, StringComparison.OrdinalIgnoreCase)) {
                progressInfo = new FullConversionProgressInfo {
                    CompletedUnits = Math.Max(progress.CompletedUnits ?? 0, 0),
                    FailedUnits = Math.Max(progress.FailedUnits ?? 0, 0),
                    TotalUnits = progress.TotalUnits.Value,
                    CurrentItemLabel = progress.CurrentItemLabel,
                };
                return true;
            }

            progressInfo = new FullConversionProgressInfo();
            if (session == null ||
                !string.Equals(session.OnboardingStage, SingerSetupOnboardingStageNames.Stage2InProgress, StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            var manifestPath = Path.Combine(session.WorkingDirectory, "full-singer-manifest.json");
            if (!File.Exists(manifestPath)) {
                return false;
            }

            try {
                var items = JsonSerializer.Deserialize<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath))
                    ?? Array.Empty<RvcBatchConversionItem>();
                if (items.Length == 0) {
                    return false;
                }
                progressInfo = new FullConversionProgressInfo {
                    CompletedUnits = items.Count(item =>
                        string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase)),
                    FailedUnits = items.Count(item =>
                        string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase)),
                    TotalUnits = items.Length,
                    CurrentItemLabel =
                        items.FirstOrDefault(item =>
                            string.Equals(item.Status, "running", StringComparison.OrdinalIgnoreCase))
                        ?.RelativePath ??
                        items.FirstOrDefault(item =>
                            !string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(item.Status, "skipped", StringComparison.OrdinalIgnoreCase))
                        ?.RelativePath ??
                        string.Empty,
                };
                return true;
            } catch {
                return false;
            }
        }

        sealed class FullConversionProgressInfo {
            public int CompletedUnits { get; init; }
            public int FailedUnits { get; init; }
            public int TotalUnits { get; init; }
            public string CurrentItemLabel { get; init; } = string.Empty;
        }
    }
}
