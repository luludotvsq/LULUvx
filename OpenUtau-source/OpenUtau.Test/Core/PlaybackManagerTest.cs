#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Audio;
using OpenUtau.Classic;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Test.Core {
    public class PlaybackManagerTest : IDisposable {
        readonly string rootPath;

        public PlaybackManagerTest() {
            rootPath = Path.Combine(Path.GetTempPath(), "luluvx-playback-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rootPath);
            ToolsManager.Inst.Initialize();
            SingerManager.Inst.Initialize();
            DocManager.Inst.Initialize(Thread.CurrentThread, TaskScheduler.Current);
            DocManager.Inst.PostOnUIThread = _ => { };
        }

        [Fact]
        public void PlayOrPauseStillStartsPlaybackForWavePartProject() {
            var audioOutput = new TestAudioOutput();
            PlaybackManager.Inst.AudioOutput = audioOutput;
            var project = Ustx.Create();
            var wavePath = Path.Combine(rootPath, "preview.wav");
            WriteWave(wavePath);
            var waveTrack = new UTrack();
            project.tracks.Add(waveTrack);
            waveTrack.TrackNo = 1;
            var wavePart = new UWavePart {
                trackNo = 1,
                position = 0,
                FilePath = wavePath,
            };
            wavePart.Load(project);
            wavePart.Peaks?.Wait(TimeSpan.FromSeconds(5));
            project.parts.Add(wavePart);
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(project));

            PlaybackManager.Inst.PlayOrPause();

            Assert.True(SpinWait.SpinUntil(() => audioOutput.PlayCalls > 0, 2000));
            Assert.True(PlaybackManager.Inst.PlayingMaster);
        }

        [Fact]
        public void StopPlaybackClearsStartingToPlayState() {
            typeof(PlaybackManager)
                .GetProperty(nameof(PlaybackManager.StartingToPlay), BindingFlags.Instance | BindingFlags.Public)!
                .SetMethod!
                .Invoke(PlaybackManager.Inst, new object[] { true });

            PlaybackManager.Inst.StopPlayback();

            Assert.False(PlaybackManager.Inst.StartingToPlay);
            Assert.False(PlaybackManager.Inst.PlayingMaster);
        }

        public void Dispose() {
            PlaybackManager.Inst.StopPlayback();
            PlaybackManager.Inst.AudioOutput = new DummyAudioOutput();
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, recursive: true);
            }
        }

        static void WriteWave(string path) {
            using var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1));
            writer.Write(new byte[44100 / 10 * 2], 0, 44100 / 10 * 2);
        }

        sealed class TestAudioOutput : IAudioOutput {
            public PlaybackState PlaybackState { get; private set; } = PlaybackState.Stopped;
            public int DeviceNumber => 0;
            public int PlayCalls { get; private set; }

            public long GetPosition() => 0;

            public List<AudioOutputDevice> GetOutputDevices() => new();

            public void Init(ISampleProvider sampleProvider) {
                PlaybackState = PlaybackState.Stopped;
            }

            public void Pause() {
                PlaybackState = PlaybackState.Paused;
            }

            public void Play() {
                PlayCalls++;
                PlaybackState = PlaybackState.Playing;
            }

            public void SelectDevice(Guid guid, int deviceNumber) { }

            public void Stop() {
                PlaybackState = PlaybackState.Stopped;
            }
        }
    }
}
