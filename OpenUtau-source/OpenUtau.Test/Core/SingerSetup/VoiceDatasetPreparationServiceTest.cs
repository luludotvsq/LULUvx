#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class VoiceDatasetPreparationServiceTest : IDisposable {
        readonly string tempRoot;
        readonly SingerSetupSessionStore sessionStore;

        public VoiceDatasetPreparationServiceTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-dataset-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "sessions"));
        }

        [Fact]
        public void PrepareCopiesSupportedFilesFromFolderAndMarksCheckpoint() {
            var sourceRoot = Path.Combine(tempRoot, "source");
            Directory.CreateDirectory(Path.Combine(sourceRoot, "nested"));
            File.WriteAllText(Path.Combine(sourceRoot, "voice-a.wav"), "a");
            File.WriteAllText(Path.Combine(sourceRoot, "nested", "voice-b.flac"), "b");
            File.WriteAllBytes(Path.Combine(sourceRoot, "nested", "empty.wav"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(sourceRoot, "notes.txt"), "ignore");

            var session = sessionStore.CreateSession();
            session.SourcePath = sourceRoot;

            var result = new VoiceDatasetPreparationService(sessionStore).Prepare(session);

            Assert.Equal(2, result.AudioFileCount);
            Assert.True(File.Exists(Path.Combine(result.DatasetPath, "voice-a.wav")));
            Assert.True(File.Exists(Path.Combine(result.DatasetPath, "nested", "voice-b.flac")));
            Assert.False(File.Exists(Path.Combine(result.DatasetPath, "nested", "empty.wav")));
            Assert.True(session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared));
            Assert.Equal(result.DatasetPath, session.PreparedDatasetPath);
            Assert.Equal(1, result.EmptyAudioFileCount);
            Assert.Contains("1 empty audio file(s) will be skipped.", result.WarningMessage);
        }

        [Fact]
        public void PrepareExtractsSupportedFilesFromZipAndIgnoresTraversal() {
            var zipPath = Path.Combine(tempRoot, "input.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create)) {
                var safeEntry = archive.CreateEntry("clips/voice-a.wav");
                using (var writer = new StreamWriter(safeEntry.Open())) {
                    writer.Write("a");
                }
                var unsafeEntry = archive.CreateEntry("../escape.wav");
                using (var writer = new StreamWriter(unsafeEntry.Open())) {
                    writer.Write("b");
                }
                var emptyEntry = archive.CreateEntry("clips/empty.wav");
                using (var writer = new StreamWriter(emptyEntry.Open())) {
                    writer.Write(string.Empty);
                }
            }

            var session = sessionStore.CreateSession();
            session.SourcePath = zipPath;

            var result = new VoiceDatasetPreparationService(sessionStore).Prepare(session);

            Assert.Equal(1, result.AudioFileCount);
            Assert.True(File.Exists(Path.Combine(result.DatasetPath, "clips", "voice-a.wav")));
            Assert.False(File.Exists(Path.Combine(result.DatasetPath, "clips", "empty.wav")));
            Assert.False(File.Exists(Path.Combine(tempRoot, "escape.wav")));
            Assert.Equal(1, result.EmptyAudioFileCount);
        }

        [Fact]
        public void PrepareSlicesSingleAudioFileIntoTrainingClips() {
            var sourcePath = Path.Combine(tempRoot, "voice.wav");
            WritePcm16Wave(sourcePath, BuildVoiceWithSilencePattern());

            var session = sessionStore.CreateSession();
            session.SourcePath = sourcePath;
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);

            var result = new VoiceDatasetPreparationService(sessionStore).Prepare(session);

            Assert.Equal(2, result.AudioFileCount);
            Assert.True(File.Exists(Path.Combine(result.DatasetPath, "clip0001.wav")));
            Assert.True(File.Exists(Path.Combine(result.DatasetPath, "clip0002.wav")));
            Assert.True(session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared));
            Assert.Equal(result.DatasetPath, session.PreparedDatasetPath);
        }

        [Fact]
        public void PrepareSingleSilentAudioFileFailsEarlyWithFriendlyStage1Message() {
            var sourcePath = Path.Combine(tempRoot, "silent.wav");
            WriteSilentWav(sourcePath, TimeSpan.FromSeconds(3));

            var session = sessionStore.CreateSession();
            session.SourcePath = sourcePath;
            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            sessionStore.Save(session);

            var exception = Assert.Throws<SingerSetupUserFacingException>(
                () => new VoiceDatasetPreparationService(sessionStore).Prepare(session));

            Assert.Equal("I need a clearer voice sample for Stage 1", exception.UserTitle);
            Assert.Contains("Your voice sample is still saved.", exception.UserBody);
            Assert.Contains("usable voice clips", exception.TechnicalDetails);
            Assert.Equal(exception.TechnicalDetails, sessionStore.TryLoad(session.SessionId)?.LastError);
            Assert.False(session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared));
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        static float[] BuildVoiceWithSilencePattern() {
            const int sampleRate = 44100;
            var voicedSegment = Enumerable.Repeat(0.32f, (int)(sampleRate * 1.5));
            var silenceSegment = Enumerable.Repeat(0f, (int)(sampleRate * 0.7));
            return voicedSegment
                .Concat(silenceSegment)
                .Concat(voicedSegment)
                .ToArray();
        }

        static void WriteSilentWav(string path, TimeSpan duration) {
            WritePcm16Wave(path, new float[(int)(44100 * duration.TotalSeconds)]);
        }

        static void WritePcm16Wave(string path, float[] samples) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var dataLength = samples.Length * sizeof(short);

            using var stream = File.Create(path);
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataLength);
            writer.Write(Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(44100);
            writer.Write(44100 * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);
            foreach (var sample in samples) {
                var clamped = Math.Clamp(sample, -1f, 1f);
                var value = clamped <= -1f
                    ? short.MinValue
                    : (short)Math.Round(clamped * short.MaxValue);
                writer.Write(value);
            }
        }
    }
}
