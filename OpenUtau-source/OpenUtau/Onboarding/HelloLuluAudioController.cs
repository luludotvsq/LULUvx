using System;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.App.Onboarding {
    public enum HelloLuluAudioMode {
        Stopped,
        OnboardingLoop,
        GeneratedDemoLoop,
    }

    public sealed class HelloLuluAudioController : SingletonBase<HelloLuluAudioController> {
        readonly object gate = new object();

        IDisposable? activeSource;

        public HelloLuluAudioMode Mode { get; private set; }

        public void StartOnboardingLoop() {
            lock (gate) {
                var provider = CreateOnboardingLoopProvider(volume: 0.18f);
                if (provider == null) {
                    return;
                }
                StartLoop(provider, HelloLuluAudioMode.OnboardingLoop);
            }
        }

        public void StartGeneratedDemoLoop(string path) {
            lock (gate) {
                var provider = CreateMusicProvider(path, loop: true, volume: 0.42f);
                if (provider == null) {
                    return;
                }
                StartLoop(provider, HelloLuluAudioMode.GeneratedDemoLoop);
            }
        }

        public void Stop() {
            lock (gate) {
                PlaybackManager.Inst.AudioOutput.Stop();
                DisposeActiveSource();
                Mode = HelloLuluAudioMode.Stopped;
            }
        }

        void StartLoop(IDisposableSampleProvider provider, HelloLuluAudioMode mode) {
            ReplaceOutput(provider, provider, mode);
        }

        void ReplaceOutput(ISampleProvider sampleProvider, IDisposable ownedSource, HelloLuluAudioMode mode) {
            PlaybackManager.Inst.AudioOutput.Stop();
            DisposeActiveSource();
            activeSource = ownedSource;
            PlaybackManager.Inst.AudioOutput.Init(sampleProvider);
            PlaybackManager.Inst.AudioOutput.Play();
            Mode = mode;
        }

        void DisposeActiveSource() {
            activeSource?.Dispose();
            activeSource = null;
        }

        IDisposableSampleProvider? CreateOnboardingLoopProvider(float volume) {
            var stemPaths = HelloLuluAssetLocator.GetStarstruckOnboardingLoopSources();
            if (!System.IO.File.Exists(stemPaths.AcapellaPath)) {
                Log.Warning("Missing Hello LULU onboarding acapella asset at {Path}", stemPaths.AcapellaPath);
                return null;
            }
            if (!System.IO.File.Exists(stemPaths.InstrumentalPath)) {
                Log.Warning("Missing Hello LULU onboarding instrumental asset at {Path}", stemPaths.InstrumentalPath);
                return null;
            }
            try {
                return new HelloLuluStemLoopSampleProvider(
                    stemPaths.AcapellaPath,
                    stemPaths.InstrumentalPath,
                    volume);
            } catch (Exception ex) {
                Log.Error(
                    ex,
                    "Failed to initialize Hello LULU onboarding loop from {AcapellaPath} and {InstrumentalPath}",
                    stemPaths.AcapellaPath,
                    stemPaths.InstrumentalPath);
                return null;
            }
        }

        IDisposableSampleProvider? CreateMusicProvider(string path, bool loop, float volume) {
            if (!System.IO.File.Exists(path)) {
                Log.Warning("Missing Hello LULU audio asset at {Path}", path);
                return null;
            }
            try {
                return new OwnedAudioFileSampleProvider(path, loop, volume);
            } catch (Exception ex) {
                Log.Error(ex, "Failed to initialize Hello LULU audio from {Path}", path);
                return null;
            }
        }

        internal interface IDisposableSampleProvider : ISampleProvider, IDisposable {
        }

        sealed class OwnedAudioFileSampleProvider : IDisposableSampleProvider {
            readonly WaveStream waveStream;
            readonly ISampleProvider sampleProvider;
            readonly bool loop;

            public OwnedAudioFileSampleProvider(string path, bool loop, float volume) {
                waveStream = Wave.OpenFile(path);
                sampleProvider = BuildSampleProvider(waveStream, volume);
                this.loop = loop;
            }

            public WaveFormat WaveFormat => sampleProvider.WaveFormat;

            public int Read(float[] buffer, int offset, int count) {
                int total = 0;
                while (total < count) {
                    int read = sampleProvider.Read(buffer, offset + total, count - total);
                    if (read == 0) {
                        if (!loop || !waveStream.CanSeek) {
                            break;
                        }
                        waveStream.Position = 0;
                        continue;
                    }
                    total += read;
                    if (!loop) {
                        break;
                    }
                }
                return total;
            }

            public void Dispose() {
                waveStream.Dispose();
            }

            static ISampleProvider BuildSampleProvider(WaveStream stream, float volume) {
                ISampleProvider provider = stream.ToSampleProvider();
                if (provider.WaveFormat.SampleRate != 44100) {
                    provider = new WdlResamplingSampleProvider(provider, 44100);
                }
                if (provider.WaveFormat.Channels == 1) {
                    provider = provider.ToStereo();
                }
                return new VolumeSampleProvider(provider) {
                    Volume = volume,
                };
            }
        }
    }
}
