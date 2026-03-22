#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class VoiceInputValidatorTest : IDisposable {
        readonly string tempRoot;
        readonly VoiceInputValidator validator = new VoiceInputValidator();

        public VoiceInputValidatorTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-voice-validator-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void ValidateRejectsEmptySingleAudioFile() {
            var path = Path.Combine(tempRoot, "empty.wav");
            File.WriteAllBytes(path, Array.Empty<byte>());

            var result = validator.Validate(path);

            Assert.False(result.IsValid);
            Assert.Equal("The selected audio file is empty.", result.ErrorMessage);
        }

        [Fact]
        public void ValidateRejectsUnreadableSingleAudioFile() {
            var path = Path.Combine(tempRoot, "broken.wav");
            File.WriteAllText(path, "not really audio");

            var result = validator.Validate(path);

            Assert.False(result.IsValid);
            Assert.Equal(
                "The selected audio file could not be read. Please choose a supported, non-corrupted recording.",
                result.ErrorMessage);
        }

        [Fact]
        public void ValidateSingleAudioFileReportsShortDurationWarningWhenMeasured() {
            var path = Path.Combine(tempRoot, "short.wav");
            WriteSilentWav(path, TimeSpan.FromSeconds(20));

            var result = validator.Validate(path);

            Assert.True(result.IsValid);
            Assert.True(result.DurationMeasurementComplete);
            Assert.True(result.TotalAudioDuration.HasValue);
            Assert.True(result.TotalAudioDuration.Value < TimeSpan.FromMinutes(5));
            Assert.Contains("Only 1 usable audio file was found", result.WarningMessage);
            Assert.Contains("I found about", result.WarningMessage);
        }

        [Fact]
        public void ValidateFolderCountsOnlyUsableAudioAndReportsWarnings() {
            var folder = Path.Combine(tempRoot, "folder");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "usable.wav"), "a");
            File.WriteAllBytes(Path.Combine(folder, "empty.flac"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "ignore");

            var result = validator.Validate(folder);

            Assert.True(result.IsValid);
            Assert.Equal(VoiceInputKind.Folder, result.InputKind);
            Assert.Equal(1, result.AudioFileCount);
            Assert.Equal(1, result.EmptyAudioFileCount);
            Assert.Equal(1, result.IgnoredFileCount);
            Assert.Contains("Only 1 usable audio file was found", result.WarningMessage);
            Assert.Contains("1 empty audio file(s) will be skipped.", result.WarningMessage);
        }

        [Fact]
        public void ValidateZipCountsOnlySafeNonEmptyAudioEntries() {
            var zipPath = Path.Combine(tempRoot, "input.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create)) {
                WriteZipEntry(archive, "clips/usable.wav", "a");
                WriteZipEntry(archive, "clips/empty.wav", string.Empty);
                WriteZipEntry(archive, "../escape.wav", "b");
                WriteZipEntry(archive, "readme.txt", "ignore");
            }

            var result = validator.Validate(zipPath);

            Assert.True(result.IsValid);
            Assert.Equal(VoiceInputKind.ZipArchive, result.InputKind);
            Assert.Equal(1, result.AudioFileCount);
            Assert.Equal(1, result.EmptyAudioFileCount);
            Assert.Equal(2, result.IgnoredFileCount);
            Assert.Contains("Only 1 usable audio file was found", result.WarningMessage);
        }

        static void WriteZipEntry(ZipArchive archive, string path, string content) {
            var entry = archive.CreateEntry(path);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        static void WriteSilentWav(string path, TimeSpan duration) {
            const short channelCount = 1;
            const short bitsPerSample = 16;
            const int sampleRate = 44100;
            int sampleCount = (int)(sampleRate * duration.TotalSeconds);
            int bytesPerSample = bitsPerSample / 8;
            int dataLength = sampleCount * channelCount * bytesPerSample;

            using var stream = File.Create(path);
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataLength);
            writer.Write(Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write(channelCount);
            writer.Write(sampleRate);
            writer.Write(sampleRate * channelCount * bytesPerSample);
            writer.Write((short)(channelCount * bytesPerSample));
            writer.Write(bitsPerSample);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);
            writer.Write(new byte[dataLength]);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
