using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenUtau.Core.SingerSetup {
    public sealed class PersonalSingerSetupStartResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public VoiceInputValidationResult Validation { get; init; } = new VoiceInputValidationResult();
        public bool ResumedExistingSession { get; init; }
    }

    public sealed class PersonalSingerSetupService {
        readonly SingerSetupSessionStore sessionStore;
        readonly VoiceInputValidator voiceInputValidator;

        public PersonalSingerSetupService(
            SingerSetupSessionStore? sessionStore = null,
            VoiceInputValidator? voiceInputValidator = null) {
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.voiceInputValidator = voiceInputValidator ?? new VoiceInputValidator();
        }

        public SingerSetupSession? TryLoadSession(string? sessionId) {
            return string.IsNullOrWhiteSpace(sessionId)
                ? null
                : sessionStore.TryLoad(sessionId);
        }

        public SingerSetupSession? TryGetLatestBuildSession() {
            return sessionStore.LoadAll()
                .FirstOrDefault(session => session.Choice == SingerSetupChoice.BuildMyOwnSinger);
        }

        public SingerSetupSession? TryGetLatestSession() {
            return sessionStore.LoadAll().FirstOrDefault();
        }

        public bool HasRecordedChoice() {
            return sessionStore.LoadAll().Any(session => session.Choice != SingerSetupChoice.None);
        }

        public VoiceInputValidationResult ValidateVoiceInput(string path) {
            return voiceInputValidator.Validate(path);
        }

        public SingerSetupSession RecordUseLuluNow(string? sessionId = null) {
            var session = ResolveSession(sessionId);
            session.Choice = SingerSetupChoice.UseLuluNow;
            session.LastError = string.Empty;
            sessionStore.Save(session);
            return session;
        }

        public PersonalSingerSetupStartResult ValidateAndSaveBuildChoice(
            string singerName,
            string sourcePath,
            string? sessionId = null) {
            if (string.IsNullOrWhiteSpace(singerName)) {
                throw new ArgumentException("A singer name is required.", nameof(singerName));
            }

            var validation = voiceInputValidator.Validate(sourcePath);
            if (!validation.IsValid) {
                throw new InvalidOperationException(validation.ErrorMessage);
            }

            var existingSession = TryLoadSession(sessionId);
            var session = ShouldReuse(existingSession, singerName, validation.SourcePath)
                ? existingSession!
                : existingSession == null
                    ? ResolveSession(sessionId)
                    : sessionStore.CreateSession();

            ApplyValidatedVoiceInput(
                session,
                singerName,
                validation,
                validation.SourcePath,
                session.PortraitPath,
                session.OriginalPortraitPath);
            sessionStore.Save(session);

            return new PersonalSingerSetupStartResult {
                Session = session,
                Validation = validation,
                ResumedExistingSession = existingSession != null
                    && string.Equals(existingSession.SessionId, session.SessionId, StringComparison.OrdinalIgnoreCase),
            };
        }

        public PersonalSingerSetupStartResult ValidateAndSaveBuildChoiceWithUploads(
            string singerName,
            string portraitPath,
            string sourcePath,
            string? sessionId = null) {
            if (string.IsNullOrWhiteSpace(singerName)) {
                throw new ArgumentException("A voicebank name is required.", nameof(singerName));
            }

            var normalizedPortraitPath = ValidatePortraitPath(portraitPath);
            var validation = voiceInputValidator.Validate(sourcePath);
            if (!validation.IsValid) {
                throw new InvalidOperationException(validation.ErrorMessage);
            }

            var existingSession = TryLoadSession(sessionId);
            var reusableSession = existingSession
                ?? TryFindReusableUploadSession(singerName, validation.SourcePath, normalizedPortraitPath);
            var session = reusableSession
                ?? ResolveSession(sessionId);
            var copiedSourcePath = CopyVoiceInputIntoSession(session, validation.SourcePath, validation.InputKind);
            var copiedPortraitPath = CopyPortraitIntoSession(session, normalizedPortraitPath);
            ApplyValidatedVoiceInput(
                session,
                singerName,
                validation,
                copiedSourcePath,
                copiedPortraitPath,
                normalizedPortraitPath);
            session.OriginalSourcePath = validation.SourcePath;
            session.OriginalPortraitPath = normalizedPortraitPath;
            sessionStore.Save(session);

            return new PersonalSingerSetupStartResult {
                Session = session,
                Validation = validation,
                ResumedExistingSession = reusableSession != null
                    && string.Equals(reusableSession.SessionId, session.SessionId, StringComparison.OrdinalIgnoreCase),
            };
        }

        SingerSetupSession ResolveSession(string? sessionId) {
            return string.IsNullOrWhiteSpace(sessionId)
                ? sessionStore.CreateSession()
                : sessionStore.TryLoad(sessionId) ?? sessionStore.CreateSession();
        }

        SingerSetupSession? TryFindReusableUploadSession(
            string singerName,
            string sourcePath,
            string portraitPath) {
            return sessionStore.LoadAll().FirstOrDefault(session =>
                session.Choice == SingerSetupChoice.BuildMyOwnSinger &&
                !session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered) &&
                ShouldReuseUpload(session, singerName, sourcePath, portraitPath));
        }

        static void ApplyValidatedVoiceInput(
            SingerSetupSession session,
            string singerName,
            VoiceInputValidationResult validation,
            string storedSourcePath,
            string? storedPortraitPath,
            string? originalPortraitPath) {
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = singerName.Trim();
            session.SourcePath = storedSourcePath;
            session.OriginalSourcePath = validation.SourcePath;
            session.VoiceInputKind = validation.InputKind;
            session.PortraitPath = storedPortraitPath ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(originalPortraitPath)) {
                session.OriginalPortraitPath = originalPortraitPath;
            }
            session.OnboardingStage = SingerSetupOnboardingStageNames.VoiceInputSaved;
            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.VoiceInputValidated,
                BuildVoiceInputMetadata(session, validation));
        }

        static Dictionary<string, string> BuildVoiceInputMetadata(
            SingerSetupSession session,
            VoiceInputValidationResult validation) {
            var metadata = new Dictionary<string, string> {
                ["audio_file_count"] = validation.AudioFileCount.ToString(),
                ["input_kind"] = validation.InputKind.ToString(),
                ["ignored_file_count"] = validation.IgnoredFileCount.ToString(),
                ["empty_audio_file_count"] = validation.EmptyAudioFileCount.ToString(),
                ["source_path"] = session.SourcePath,
                ["original_source_path"] = validation.SourcePath,
                ["singer_name"] = session.SingerName,
                ["warning_message"] = validation.WarningMessage,
            };
            if (!string.IsNullOrWhiteSpace(session.PortraitPath)) {
                metadata["portrait_path"] = session.PortraitPath;
            }
            if (!string.IsNullOrWhiteSpace(session.OriginalPortraitPath)) {
                metadata["original_portrait_path"] = session.OriginalPortraitPath;
            }
            if (validation.TotalAudioDuration.HasValue) {
                metadata["total_audio_duration"] = validation.TotalAudioDuration.Value.ToString();
            }
            metadata["duration_measurement_complete"] = validation.DurationMeasurementComplete.ToString();
            return metadata;
        }

        static string ValidatePortraitPath(string portraitPath) {
            if (string.IsNullOrWhiteSpace(portraitPath)) {
                throw new ArgumentException("A voicebank image is required.", nameof(portraitPath));
            }
            if (!File.Exists(portraitPath)) {
                throw new InvalidOperationException("The selected voicebank image could not be found.");
            }
            var extension = Path.GetExtension(portraitPath);
            if (!supportedPortraitExtensions.Contains(extension)) {
                throw new InvalidOperationException($"Unsupported voicebank image format: {extension}");
            }
            if (new FileInfo(portraitPath).Length <= 0) {
                throw new InvalidOperationException("The selected voicebank image is empty.");
            }
            return portraitPath;
        }

        static readonly HashSet<string> supportedPortraitExtensions = new HashSet<string>(
            new[] { ".png", ".jpg", ".jpeg", ".webp" },
            StringComparer.OrdinalIgnoreCase);

        static string CopyPortraitIntoSession(SingerSetupSession session, string portraitPath) {
            var portraitRoot = Path.Combine(session.WorkingDirectory, "uploads", "portrait");
            RecreateDirectory(portraitRoot);
            var destination = Path.Combine(portraitRoot, Path.GetFileName(portraitPath));
            File.Copy(portraitPath, destination, overwrite: true);
            return destination;
        }

        static string CopyVoiceInputIntoSession(
            SingerSetupSession session,
            string sourcePath,
            VoiceInputKind inputKind) {
            var audioRoot = Path.Combine(session.WorkingDirectory, "uploads", "audio");
            RecreateDirectory(audioRoot);
            return inputKind switch {
                VoiceInputKind.Folder => CopyVoiceInputFolder(sourcePath, audioRoot),
                VoiceInputKind.SingleFile => CopyVoiceInputFile(sourcePath, audioRoot),
                VoiceInputKind.ZipArchive => CopyVoiceInputFile(sourcePath, audioRoot),
                _ => throw new InvalidOperationException("Unsupported voice input kind."),
            };
        }

        static string CopyVoiceInputFile(string sourcePath, string audioRoot) {
            var destination = Path.Combine(audioRoot, Path.GetFileName(sourcePath));
            File.Copy(sourcePath, destination, overwrite: true);
            return destination;
        }

        static string CopyVoiceInputFolder(string sourcePath, string audioRoot) {
            var folderName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(folderName)) {
                folderName = "voice-input";
            }
            var destinationRoot = Path.Combine(audioRoot, folderName);
            foreach (var directory in Directory.EnumerateDirectories(sourcePath, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourcePath, directory);
                Directory.CreateDirectory(Path.Combine(destinationRoot, relativePath));
            }
            Directory.CreateDirectory(destinationRoot);
            foreach (var file in Directory.EnumerateFiles(sourcePath, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourcePath, file);
                var destination = Path.Combine(destinationRoot, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
            return destinationRoot;
        }

        static void RecreateDirectory(string path) {
            if (Directory.Exists(path)) {
                Directory.Delete(path, recursive: true);
            }
            Directory.CreateDirectory(path);
        }

        static bool ShouldReuse(
            SingerSetupSession? session,
            string singerName,
            string sourcePath) {
            if (session == null) {
                return false;
            }
            return string.Equals(session.SingerName, singerName.Trim(), StringComparison.Ordinal)
                && PathsMatch(session.OriginalSourcePath, session.SourcePath, sourcePath);
        }

        static bool ShouldReuseUpload(
            SingerSetupSession session,
            string singerName,
            string sourcePath,
            string portraitPath) {
            return string.Equals(session.SingerName, singerName.Trim(), StringComparison.Ordinal)
                && PathsMatch(session.OriginalSourcePath, session.SourcePath, sourcePath)
                && PathsMatch(session.OriginalPortraitPath, session.PortraitPath, portraitPath);
        }

        static bool PathsMatch(string originalPath, string storedPath, string candidatePath) {
            return string.Equals(
                    string.IsNullOrWhiteSpace(originalPath) ? storedPath : originalPath,
                    candidatePath,
                    StringComparison.OrdinalIgnoreCase);
        }
    }
}
