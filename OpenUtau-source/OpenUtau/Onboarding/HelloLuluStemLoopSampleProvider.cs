using System;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core.Format;

namespace OpenUtau.App.Onboarding {
    internal sealed class HelloLuluStemLoopSampleProvider : HelloLuluAudioController.IDisposableSampleProvider {
        readonly LoopingAudioInput acapellaInput;
        readonly LoopingAudioInput instrumentalInput;
        readonly float volume;

        float[] acapellaBuffer = Array.Empty<float>();
        float[] instrumentalBuffer = Array.Empty<float>();

        public HelloLuluStemLoopSampleProvider(
            string acapellaPath,
            string instrumentalPath,
            float volume) {
            acapellaInput = new LoopingAudioInput(acapellaPath);
            instrumentalInput = new LoopingAudioInput(instrumentalPath);
            this.volume = volume;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count) {
            EnsureBuffers(count);
            var total = 0;
            while (total < count) {
                var remaining = count - total;
                var readAcapella = acapellaInput.Read(acapellaBuffer, remaining);
                var readInstrumental = instrumentalInput.Read(instrumentalBuffer, remaining);
                var framesToMix = Math.Min(readAcapella, readInstrumental);

                if (framesToMix == 0) {
                    if (!TryRewindTogether()) {
                        break;
                    }
                    continue;
                }

                for (var i = 0; i < framesToMix; i++) {
                    buffer[offset + total + i] = (acapellaBuffer[i] + instrumentalBuffer[i]) * volume;
                }
                total += framesToMix;

                if (readAcapella != readInstrumental && !TryRewindTogether()) {
                    break;
                }
            }
            return total;
        }

        public void Dispose() {
            acapellaInput.Dispose();
            instrumentalInput.Dispose();
        }

        void EnsureBuffers(int count) {
            if (acapellaBuffer.Length < count) {
                acapellaBuffer = new float[count];
            }
            if (instrumentalBuffer.Length < count) {
                instrumentalBuffer = new float[count];
            }
        }

        bool TryRewindTogether() {
            if (!acapellaInput.CanLoop || !instrumentalInput.CanLoop) {
                return false;
            }
            acapellaInput.Rewind();
            instrumentalInput.Rewind();
            return true;
        }

        sealed class LoopingAudioInput : IDisposable {
            readonly WaveStream stream;
            readonly ISampleProvider sampleProvider;

            public LoopingAudioInput(string path) {
                stream = Wave.OpenFile(path);
                sampleProvider = BuildSampleProvider(stream);
            }

            public bool CanLoop => stream.CanSeek;

            public int Read(float[] buffer, int count) {
                Array.Clear(buffer, 0, count);
                return sampleProvider.Read(buffer, 0, count);
            }

            public void Rewind() {
                stream.Position = 0;
            }

            public void Dispose() {
                stream.Dispose();
            }

            static ISampleProvider BuildSampleProvider(WaveStream stream) {
                ISampleProvider provider = stream.ToSampleProvider();
                if (provider.WaveFormat.SampleRate != 44100) {
                    provider = new WdlResamplingSampleProvider(provider, 44100);
                }
                return provider.WaveFormat.Channels switch {
                    1 => provider.ToStereo(),
                    2 => provider,
                    _ => throw new InvalidOperationException(
                        "Hello LULU onboarding audio only supports mono or stereo stems."),
                };
            }
        }
    }
}
