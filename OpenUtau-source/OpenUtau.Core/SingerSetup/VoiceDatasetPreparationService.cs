using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core.Analysis;
using OpenUtau.Core.Format;

namespace OpenUtau.Core.SingerSetup {
    public sealed class VoiceDatasetPreparationResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public string DatasetPath { get; init; } = string.Empty;
        public int AudioFileCount { get; init; }
        public int EmptyAudioFileCount { get; init; }
        public string WarningMessage { get; init; } = string.Empty;
    }

    public interface IVoiceDatasetPreparationService {
        VoiceDatasetPreparationResult Prepare(SingerSetupSession session, bool force = false);
    }

    public sealed class VoiceDatasetPreparationService : IVoiceDatasetPreparationService {
        readonly SingerSetupSessionStore sessionStore;
        readonly VoiceInputValidator voiceInputValidator;

        public VoiceDatasetPreparationService(
            SingerSetupSessionStore? sessionStore = null,
            VoiceInputValidator? voiceInputValidator = null) {
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.voiceInputValidator = voiceInputValidator ?? new VoiceInputValidator();
        }

        public VoiceDatasetPreparationResult Prepare(
            SingerSetupSession session,
            bool force = false) {
            if (session == null) {
                throw new ArgumentNullException(nameof(session));
            }
            if (string.IsNullOrWhiteSpace(session.SourcePath)) {
                throw new InvalidOperationException("A validated voice sample is required before dataset preparation.");
            }
            if (string.IsNullOrWhiteSpace(session.WorkingDirectory)) {
                throw new InvalidOperationException("The singer setup session is missing a working directory.");
            }

            var validation = voiceInputValidator.Validate(session.SourcePath);
            if (!validation.IsValid) {
                throw new InvalidOperationException(validation.ErrorMessage);
            }

            if (!force &&
                session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared) &&
                !string.IsNullOrWhiteSpace(session.PreparedDatasetPath) &&
                Directory.Exists(session.PreparedDatasetPath)) {
                return new VoiceDatasetPreparationResult {
                    Session = session,
                    DatasetPath = session.PreparedDatasetPath,
                    AudioFileCount = CountAudioFiles(session.PreparedDatasetPath),
                    EmptyAudioFileCount = validation.EmptyAudioFileCount,
                    WarningMessage = validation.WarningMessage,
                };
            }

            var datasetRoot = Path.Combine(session.WorkingDirectory, "Dataset", "raw");
            RecreateDirectory(datasetRoot);

            var audioFileCount = validation.InputKind switch {
                VoiceInputKind.SingleFile => SliceSingleFile(session, validation.SourcePath, datasetRoot),
                VoiceInputKind.Folder => CopyDirectory(validation.SourcePath, datasetRoot),
                VoiceInputKind.ZipArchive => ExtractArchive(validation.SourcePath, datasetRoot),
                _ => throw new InvalidOperationException("Unsupported voice input type."),
            };

            session.SourcePath = validation.SourcePath;
            session.VoiceInputKind = validation.InputKind;
            session.PreparedDatasetPath = datasetRoot;
            session.LastError = string.Empty;
            session.MarkCheckpoint(
                SingerSetupCheckpointNames.DatasetPrepared,
                new Dictionary<string, string> {
                    ["audio_file_count"] = audioFileCount.ToString(),
                    ["dataset_path"] = datasetRoot,
                    ["input_kind"] = validation.InputKind.ToString(),
                    ["empty_audio_file_count"] = validation.EmptyAudioFileCount.ToString(),
                    ["ignored_file_count"] = validation.IgnoredFileCount.ToString(),
                    ["warning_message"] = validation.WarningMessage,
                });
            sessionStore.Save(session);

            return new VoiceDatasetPreparationResult {
                Session = session,
                DatasetPath = datasetRoot,
                AudioFileCount = audioFileCount,
                EmptyAudioFileCount = validation.EmptyAudioFileCount,
                WarningMessage = validation.WarningMessage,
            };
        }

        int SliceSingleFile(SingerSetupSession session, string sourcePath, string datasetRoot) {
            float[] monoSamples;
            try {
                monoSamples = ReadMonoSamples(sourcePath);
            } catch (Exception ex) {
                throw SaveAndWrapSingleFileFailure(
                    session,
                    "I couldn't read this recording well enough to split it into training clips.",
                    ex);
            }

            var chunks = AudioSlicer.Slice(monoSamples)
                .Where(chunk => chunk.samples.Length > 0)
                .ToArray();
            if (chunks.Length == 0) {
                throw SaveAndWrapSingleFileFailure(
                    session,
                    "I couldn't find any usable voice clips after splitting this recording for training.");
            }

            for (var i = 0; i < chunks.Length; i++) {
                var destination = Path.Combine(datasetRoot, $"clip{i + 1:0000}.wav");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                WriteMonoWave(destination, chunks[i].samples);
            }
            return chunks.Length;
        }

        int CopyDirectory(string sourceRoot, string datasetRoot) {
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.*", SearchOption.AllDirectories)
                .Where(IsUsableAudioFile)) {
                var relativePath = Path.GetRelativePath(sourceRoot, file);
                var destination = Path.Combine(datasetRoot, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
                count++;
            }
            return count;
        }

        int ExtractArchive(string archivePath, string datasetRoot) {
            var count = 0;
            using var archive = ZipFile.OpenRead(archivePath);
            foreach (var entry in archive.Entries.Where(entry =>
                !string.IsNullOrWhiteSpace(entry.Name) &&
                IsSupportedAudioFile(entry.FullName) &&
                entry.Length > 0)) {
                var destination = GetSafeDestinationPath(datasetRoot, entry.FullName);
                if (destination == null) {
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);
                count++;
            }
            return count;
        }

        static string? GetSafeDestinationPath(string datasetRoot, string relativePath) {
            var destination = Path.GetFullPath(Path.Combine(datasetRoot, relativePath));
            return destination.StartsWith(Path.GetFullPath(datasetRoot), StringComparison.OrdinalIgnoreCase)
                ? destination
                : null;
        }

        bool IsSupportedAudioFile(string path) {
            return voiceInputValidator.SupportedAudioExtensions.Contains(Path.GetExtension(path));
        }

        bool IsUsableAudioFile(string path) {
            return IsSupportedAudioFile(path) && new FileInfo(path).Length > 0;
        }

        int CountAudioFiles(string datasetRoot) {
            return Directory.EnumerateFiles(datasetRoot, "*.*", SearchOption.AllDirectories)
                .Count(IsSupportedAudioFile);
        }

        SingerSetupUserFacingException SaveAndWrapSingleFileFailure(
            SingerSetupSession session,
            string technicalDetails,
            Exception? innerException = null) {
            session.LastError = technicalDetails;
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I need a clearer voice sample for Stage 1",
                "Your voice sample is still saved. Please try a recording with clear, audible voice, and I'll split it into training clips before Stage 1 continues.",
                technicalDetails,
                innerException);
        }

        static float[] ReadMonoSamples(string path) {
            using var stream = Wave.OpenFile(path);
            var channelCount = Math.Max(1, stream.WaveFormat.Channels);
            var samples = Wave.GetSamples(stream.ToSampleProvider());
            return channelCount == 1
                ? samples
                : ToMono(samples, channelCount);
        }

        static float[] ToMono(float[] samples, int channels) {
            var monoSamples = new float[samples.Length / channels];
            for (var i = 0; i < monoSamples.Length; i++) {
                var sum = 0f;
                var offset = i * channels;
                for (var channel = 0; channel < channels; channel++) {
                    sum += samples[offset + channel];
                }
                monoSamples[i] = sum / channels;
            }
            return monoSamples;
        }

        static void WriteMonoWave(string path, float[] samples) {
            using var writer = new WaveFileWriter(path, new WaveFormat(AudioSlicer.SampleRate, 16, 1));
            var buffer = new byte[samples.Length * sizeof(short)];
            for (var i = 0; i < samples.Length; i++) {
                BinaryPrimitives.WriteInt16LittleEndian(
                    buffer.AsSpan(i * sizeof(short), sizeof(short)),
                    ToPcm16(samples[i]));
            }
            writer.Write(buffer, 0, buffer.Length);
        }

        static short ToPcm16(float sample) {
            var clamped = Math.Clamp(sample, -1f, 1f);
            if (clamped <= -1f) {
                return short.MinValue;
            }
            return (short)Math.Round(clamped * short.MaxValue);
        }

        static void RecreateDirectory(string path) {
            if (Directory.Exists(path)) {
                Directory.Delete(path, recursive: true);
            }
            Directory.CreateDirectory(path);
        }
    }
}
