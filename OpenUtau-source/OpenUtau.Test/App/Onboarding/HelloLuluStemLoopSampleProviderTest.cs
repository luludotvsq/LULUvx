#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using OpenUtau.App.Onboarding;
using Xunit;

namespace OpenUtau.Test.App.Onboarding {
    public class HelloLuluStemLoopSampleProviderTest : IDisposable {
        readonly string tempRoot;

        public HelloLuluStemLoopSampleProviderTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-onboarding-loop-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void ReadMixesAcapellaAndInstrumentalIntoFullSongFrames() {
            var acapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav");
            var instrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav");
            WritePcm16Wave(acapellaPath, new[] { 0.25f, -0.25f });
            WritePcm16Wave(instrumentalPath, new[] { 0.5f, 0.1f });

            using var provider = new HelloLuluStemLoopSampleProvider(acapellaPath, instrumentalPath, volume: 0.18f);
            var buffer = new float[4];

            var read = provider.Read(buffer, 0, buffer.Length);

            Assert.Equal(4, read);
            Assert.InRange(buffer[0], 0.12f, 0.15f);
            Assert.InRange(buffer[1], 0.12f, 0.15f);
            Assert.InRange(buffer[2], -0.04f, -0.01f);
            Assert.InRange(buffer[3], -0.04f, -0.01f);
        }

        [Fact]
        public void ReadLoopsBothStemsTogetherWhenTheSongRestarts() {
            var acapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav");
            var instrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav");
            WritePcm16Wave(acapellaPath, new[] { 0.4f, 0.0f });
            WritePcm16Wave(instrumentalPath, new[] { 0.05f, 0.2f });

            using var provider = new HelloLuluStemLoopSampleProvider(acapellaPath, instrumentalPath, volume: 1.0f);
            var buffer = new float[6];

            var read = provider.Read(buffer, 0, buffer.Length);

            Assert.Equal(6, read);
            Assert.InRange(buffer[0], 0.43f, 0.47f);
            Assert.InRange(buffer[1], 0.43f, 0.47f);
            Assert.InRange(buffer[2], 0.18f, 0.22f);
            Assert.InRange(buffer[3], 0.18f, 0.22f);
            Assert.InRange(buffer[4], 0.43f, 0.47f);
            Assert.InRange(buffer[5], 0.43f, 0.47f);
        }

        static void WritePcm16Wave(string path, float[] samples, int sampleRate = 44100) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var dataLength = samples.Length * sizeof(short);

            using var stream = File.Create(path);
            using var writer = new BinaryWriter(stream);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataLength);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);

            var buffer = new byte[dataLength];
            for (var i = 0; i < samples.Length; i++) {
                var clamped = Math.Clamp(samples[i], -1f, 1f);
                var value = clamped <= -1f
                    ? short.MinValue
                    : (short)Math.Round(clamped * short.MaxValue);
                BinaryPrimitives.WriteInt16LittleEndian(
                    buffer.AsSpan(i * sizeof(short), sizeof(short)),
                    value);
            }
            writer.Write(buffer);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
