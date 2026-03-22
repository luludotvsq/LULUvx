#nullable enable
using System;
using System.IO;
using System.Text;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerSetupServiceTest : IDisposable {
        readonly string rootPath;

        public PersonalSingerSetupServiceTest() {
            rootPath = Path.Combine(Path.GetTempPath(), "luluvx-setup-service-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rootPath);
        }

        [Fact]
        public void HasRecordedChoiceReturnsFalseWhenNoSessionsExist() {
            var service = CreateService();

            Assert.False(service.HasRecordedChoice());
            Assert.Null(service.TryGetLatestSession());
        }

        [Fact]
        public void HasRecordedChoiceReturnsTrueAfterUseLuluNowIsSaved() {
            var service = CreateService();

            var session = service.RecordUseLuluNow();

            Assert.True(service.HasRecordedChoice());
            Assert.Equal(session.SessionId, service.TryGetLatestSession()?.SessionId);
        }

        [Fact]
        public void ValidateAndSaveBuildChoiceWithUploadsCopiesInputsIntoSessionWorkingDirectory() {
            var service = CreateService();
            var portraitPath = Path.Combine(rootPath, "portrait.png");
            var audioPath = Path.Combine(rootPath, "input.wav");
            File.WriteAllBytes(portraitPath, Encoding.ASCII.GetBytes("png"));
            WriteSilentWav(audioPath, TimeSpan.FromSeconds(30));

            var result = service.ValidateAndSaveBuildChoiceWithUploads(
                "Test Voice",
                portraitPath,
                audioPath);

            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated));
            Assert.Equal(SingerSetupOnboardingStageNames.VoiceInputSaved, result.Session.OnboardingStage);
            Assert.Equal(portraitPath, result.Session.OriginalPortraitPath);
            Assert.Equal(audioPath, result.Session.OriginalSourcePath);
            Assert.StartsWith(result.Session.WorkingDirectory, result.Session.PortraitPath);
            Assert.StartsWith(result.Session.WorkingDirectory, result.Session.SourcePath);
            Assert.True(File.Exists(result.Session.PortraitPath));
            Assert.True(File.Exists(result.Session.SourcePath));
            Assert.False(string.Equals(portraitPath, result.Session.PortraitPath, StringComparison.OrdinalIgnoreCase));
            Assert.False(string.Equals(audioPath, result.Session.SourcePath, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void ValidateAndSaveBuildChoiceWithUploadsRejectsUnreadableSingleAudioFile() {
            var service = CreateService();
            var portraitPath = Path.Combine(rootPath, "portrait.png");
            var audioPath = Path.Combine(rootPath, "broken.wav");
            File.WriteAllBytes(portraitPath, Encoding.ASCII.GetBytes("png"));
            File.WriteAllText(audioPath, "not really audio");

            var exception = Assert.Throws<InvalidOperationException>(() => service.ValidateAndSaveBuildChoiceWithUploads(
                "Test Voice",
                portraitPath,
                audioPath));

            Assert.Equal(
                "The selected audio file could not be read. Please choose a supported, non-corrupted recording.",
                exception.Message);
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
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, recursive: true);
            }
        }

        PersonalSingerSetupService CreateService() {
            return new PersonalSingerSetupService(
                sessionStore: new SingerSetupSessionStore(rootPath: rootPath));
        }
    }
}
