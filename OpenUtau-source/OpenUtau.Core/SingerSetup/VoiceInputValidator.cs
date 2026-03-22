using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using OpenUtau.Core.Format;

namespace OpenUtau.Core.SingerSetup {
    public sealed class VoiceInputValidationResult {
        public bool IsValid { get; init; }
        public VoiceInputKind InputKind { get; init; }
        public string SourcePath { get; init; } = string.Empty;
        public int AudioFileCount { get; init; }
        public int IgnoredFileCount { get; init; }
        public int EmptyAudioFileCount { get; init; }
        public TimeSpan? TotalAudioDuration { get; init; }
        public bool DurationMeasurementComplete { get; init; }
        public string WarningMessage { get; init; } = string.Empty;
        public string ErrorMessage { get; init; } = string.Empty;
    }

    public sealed class VoiceInputValidator {
        static readonly TimeSpan minimumRecommendedDuration = TimeSpan.FromMinutes(5);
        static readonly HashSet<string> supportedAudioExtensions = new HashSet<string>(
            new[] { ".wav", ".mp3", ".flac", ".ogg", ".opus", ".m4a", ".aac" },
            StringComparer.OrdinalIgnoreCase);

        public VoiceInputValidationResult Validate(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return Invalid(path, "A voice sample path is required.");
            }
            if (Directory.Exists(path)) {
                return ValidateDirectory(path);
            }
            if (!File.Exists(path)) {
                return Invalid(path, "The selected voice sample could not be found.");
            }
            var extension = Path.GetExtension(path);
            if (supportedAudioExtensions.Contains(extension)) {
                var fileInfo = new FileInfo(path);
                if (fileInfo.Length <= 0) {
                    return Invalid(path, "The selected audio file is empty.");
                }
                if (!TryMeasureDuration(path, out var measuredDuration)) {
                    return Invalid(
                        path,
                        "The selected audio file could not be read. Please choose a supported, non-corrupted recording.");
                }
                return new VoiceInputValidationResult {
                    IsValid = true,
                    InputKind = VoiceInputKind.SingleFile,
                    SourcePath = path,
                    AudioFileCount = 1,
                    TotalAudioDuration = measuredDuration,
                    DurationMeasurementComplete = true,
                    WarningMessage = BuildWarningMessage(1, 0, measuredDuration, durationMeasurementComplete: true),
                };
            }
            if (string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase)) {
                return ValidateZipArchive(path);
            }
            return Invalid(path, $"Unsupported voice sample format: {extension}");
        }

        public IReadOnlyCollection<string> SupportedAudioExtensions => supportedAudioExtensions;

        VoiceInputValidationResult ValidateDirectory(string path) {
            var files = Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories).ToArray();
            var supportedFiles = files
                .Where(file => supportedAudioExtensions.Contains(Path.GetExtension(file)))
                .ToArray();
            var usableFiles = supportedFiles
                .Where(file => new FileInfo(file).Length > 0)
                .ToArray();
            var emptyAudioFileCount = supportedFiles.Length - usableFiles.Length;
            if (usableFiles.Length == 0) {
                return emptyAudioFileCount > 0
                    ? Invalid(path, "The selected folder only contains empty audio files.")
                    : Invalid(path, "The selected folder does not contain any supported audio files.");
            }
            var totalDuration = TimeSpan.Zero;
            var measuredCount = 0;
            foreach (var file in usableFiles) {
                if (TryMeasureDuration(file, out var duration)) {
                    totalDuration += duration;
                    measuredCount++;
                }
            }
            var durationMeasurementComplete = measuredCount == usableFiles.Length;
            return new VoiceInputValidationResult {
                IsValid = true,
                InputKind = VoiceInputKind.Folder,
                SourcePath = path,
                AudioFileCount = usableFiles.Length,
                IgnoredFileCount = files.Length - supportedFiles.Length,
                EmptyAudioFileCount = emptyAudioFileCount,
                TotalAudioDuration = measuredCount > 0 ? totalDuration : null,
                DurationMeasurementComplete = durationMeasurementComplete,
                WarningMessage = BuildWarningMessage(
                    usableFiles.Length,
                    emptyAudioFileCount,
                    measuredCount > 0 ? totalDuration : null,
                    durationMeasurementComplete),
            };
        }

        VoiceInputValidationResult ValidateZipArchive(string path) {
            using var archive = ZipFile.OpenRead(path);
            var fileEntries = archive.Entries
                .Where(entry => !string.IsNullOrEmpty(entry.Name))
                .ToArray();
            var supportedEntries = fileEntries
                .Where(entry => supportedAudioExtensions.Contains(Path.GetExtension(entry.Name)))
                .ToArray();
            var safeSupportedEntries = supportedEntries
                .Where(entry => IsSafeRelativePath(entry.FullName))
                .ToArray();
            var usableEntries = safeSupportedEntries
                .Where(entry => entry.Length > 0)
                .ToArray();
            var emptyAudioFileCount = safeSupportedEntries.Length - usableEntries.Length;
            if (usableEntries.Length == 0) {
                return emptyAudioFileCount > 0
                    ? Invalid(path, "The selected zip archive only contains empty audio files.")
                    : Invalid(path, "The selected zip archive does not contain any supported audio files.");
            }
            return new VoiceInputValidationResult {
                IsValid = true,
                InputKind = VoiceInputKind.ZipArchive,
                SourcePath = path,
                AudioFileCount = usableEntries.Length,
                IgnoredFileCount = fileEntries.Length - safeSupportedEntries.Length,
                EmptyAudioFileCount = emptyAudioFileCount,
                WarningMessage = BuildWarningMessage(usableEntries.Length, emptyAudioFileCount, null, false),
            };
        }

        static bool IsSafeRelativePath(string relativePath) {
            var sandboxRoot = Path.Combine(Path.GetTempPath(), "luluvx-voice-input-validation");
            var combined = Path.GetFullPath(Path.Combine(sandboxRoot, relativePath));
            return combined.StartsWith(Path.GetFullPath(sandboxRoot), StringComparison.OrdinalIgnoreCase);
        }

        static bool TryMeasureDuration(string path, out TimeSpan duration) {
            try {
                using var reader = Wave.OpenFile(path);
                duration = reader.TotalTime;
                return duration > TimeSpan.Zero;
            } catch {
                duration = TimeSpan.Zero;
                return false;
            }
        }

        static string BuildWarningMessage(
            int audioFileCount,
            int emptyAudioFileCount,
            TimeSpan? totalDuration,
            bool durationMeasurementComplete) {
            var warnings = new List<string>();
            if (audioFileCount == 1) {
                warnings.Add("Only 1 usable audio file was found, so training quality may be limited.");
            }
            if (emptyAudioFileCount > 0) {
                warnings.Add($"{emptyAudioFileCount} empty audio file(s) will be skipped.");
            }
            if (durationMeasurementComplete &&
                totalDuration.HasValue &&
                totalDuration.Value > TimeSpan.Zero &&
                totalDuration.Value < minimumRecommendedDuration) {
                warnings.Add(
                    $"I found about {FormatDuration(totalDuration.Value)} of usable audio, so training quality may be limited.");
            }
            return string.Join(" ", warnings);
        }

        static string FormatDuration(TimeSpan duration) {
            if (duration.TotalMinutes >= 1) {
                return $"{Math.Round(duration.TotalMinutes, 1):0.#} minutes";
            }
            return $"{Math.Round(duration.TotalSeconds):0} seconds";
        }

        static VoiceInputValidationResult Invalid(string path, string message) {
            return new VoiceInputValidationResult {
                IsValid = false,
                InputKind = VoiceInputKind.Unknown,
                SourcePath = path,
                ErrorMessage = message,
            };
        }
    }
}
