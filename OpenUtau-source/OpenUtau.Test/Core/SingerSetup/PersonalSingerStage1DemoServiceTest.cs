#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Newtonsoft.Json;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerStage1DemoServiceTest : IDisposable {
        readonly string tempRoot;

        public PersonalSingerStage1DemoServiceTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-stage1-demo-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public async Task RunAsyncConvertsAndMixesStage1Demo() {
            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "Sessions"));
            var session = CreateSession(sessionStore, "Test Singer");

            var acapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav");
            var instrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav");
            WriteWave(acapellaPath, 44100, seconds: 1.2);
            WriteWave(instrumentalPath, 44100, seconds: 1.8);

            var demoService = new PersonalSingerStage1DemoService(
                sessionStore: sessionStore,
                batchConverter: new RvcBatchConverter(
                    processRunner: new StubProcessRunner(),
                    runtimeResolver: new StubRuntimeResolver(tempRoot),
                    ffmpegLocator: new StubFfmpegLocator(null)));

            var result = await demoService.RunAsync(new PersonalSingerStage1DemoRequest {
                SessionId = session.SessionId,
                ModelPath = session.TrainedModelPath,
                AcapellaPath = acapellaPath,
                InstrumentalPath = instrumentalPath,
            });

            Assert.True(File.Exists(result.DemoVocalPath));
            Assert.True(File.Exists(result.DemoMixPath));
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.DemoVocalConverted));
            Assert.True(result.Session.HasCheckpoint(SingerSetupCheckpointNames.DemoMixCreated));
            Assert.Equal(SingerSetupOnboardingStageNames.Stage1Reveal, result.Session.OnboardingStage);

            var manifest = JsonConvert.DeserializeObject<RvcBatchConversionItem[]>(File.ReadAllText(result.ManifestPath))
                ?? Array.Empty<RvcBatchConversionItem>();
            Assert.Single(manifest);
            Assert.Equal(acapellaPath, manifest[0].SourceWav);

            using var mixReader = new WaveFileReader(result.DemoMixPath);
            Assert.Equal(44100, mixReader.WaveFormat.SampleRate);
            Assert.True(mixReader.TotalTime.TotalMilliseconds >= 1700);
        }

        [Fact]
        public async Task RunAsyncMatchesDemoMixToReferenceSongBalance() {
            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "Sessions"));
            var session = CreateSession(sessionStore, "Reference Singer");

            var acapellaPath = Path.Combine(tempRoot, "Starstruck acapella.wav");
            var instrumentalPath = Path.Combine(tempRoot, "Starstruck INST.wav");
            WriteSineWave(acapellaPath, 44100, seconds: 1.0, frequencyHz: 220f, amplitude: 0.26f, channels: 1);
            WriteSineWave(instrumentalPath, 44100, seconds: 1.0, frequencyHz: 440f, amplitude: 0.18f, channels: 2);

            var demoService = new PersonalSingerStage1DemoService(
                sessionStore: sessionStore,
                batchConverter: new RvcBatchConverter(
                    processRunner: new ScaledCopyProcessRunner(gain: 0.2f),
                    runtimeResolver: new StubRuntimeResolver(tempRoot),
                    ffmpegLocator: new StubFfmpegLocator(null)));

            var result = await demoService.RunAsync(new PersonalSingerStage1DemoRequest {
                SessionId = session.SessionId,
                ModelPath = session.TrainedModelPath,
                AcapellaPath = acapellaPath,
                InstrumentalPath = instrumentalPath,
            });

            var sourceAcapella = ReadWaveSamples(acapellaPath);
            var instrumental = ReadWaveSamples(instrumentalPath);
            var demoMix = ReadWaveSamples(result.DemoMixPath);
            var referenceMix = Mix(ToStereo(sourceAcapella), ToStereo(instrumental));

            var outputRms = CalculateRms(ToStereo(demoMix));
            var referenceRms = CalculateRms(referenceMix);
            var instrumentalRms = CalculateRms(ToStereo(instrumental));

            Assert.True(referenceRms > 0f);
            Assert.True(Math.Abs(outputRms - referenceRms) / referenceRms < 0.05f);
            Assert.True(Math.Abs(outputRms - referenceRms) < Math.Abs(instrumentalRms - referenceRms));
            Assert.True(CalculateRms(Subtract(ToStereo(demoMix), ToStereo(instrumental))) > 0.05f);
            Assert.True(CalculatePeak(ToStereo(demoMix)) <= CalculatePeak(referenceMix) + 0.03f);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        SingerSetupSession CreateSession(SingerSetupSessionStore sessionStore, string singerName) {
            var session = sessionStore.CreateSession();
            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.SingerName = singerName;
            session.TrainedModelPath = Path.Combine(tempRoot, "weights", $"{singerName}.pth");
            Directory.CreateDirectory(Path.GetDirectoryName(session.TrainedModelPath)!);
            File.WriteAllText(session.TrainedModelPath, "model");
            session.MarkCheckpoint(SingerSetupCheckpointNames.ModelTrained);
            sessionStore.Save(session);
            return session;
        }

        static void WriteWave(string path, int sampleRate, double seconds) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, 16, 1));
            var totalSamples = (int)(sampleRate * seconds);
            var buffer = new byte[totalSamples * 2];
            writer.Write(buffer, 0, buffer.Length);
        }

        static void WriteSineWave(string path, int sampleRate, double seconds, float frequencyHz, float amplitude, int channels) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, 16, channels));
            var totalFrames = (int)(sampleRate * seconds);
            for (var frame = 0; frame < totalFrames; frame++) {
                var sample = (float)(Math.Sin(frame * 2 * Math.PI * frequencyHz / sampleRate) * amplitude);
                for (var channel = 0; channel < channels; channel++) {
                    writer.WriteSample(sample);
                }
            }
        }

        static AudioData ReadWaveSamples(string path) {
            using var reader = new AudioFileReader(path);
            var samples = new List<float>();
            var buffer = new float[4096];
            while (true) {
                var read = reader.Read(buffer, 0, buffer.Length);
                if (read == 0) {
                    break;
                }
                for (var i = 0; i < read; i++) {
                    samples.Add(buffer[i]);
                }
            }
            return new AudioData(reader.WaveFormat.Channels, samples.ToArray());
        }

        static float[] ToStereo(AudioData audio) {
            if (audio.Channels == 2) {
                return audio.Samples;
            }
            if (audio.Channels != 1) {
                throw new InvalidOperationException($"Unexpected channel count {audio.Channels}.");
            }
            var stereo = new float[audio.Samples.Length * 2];
            for (var i = 0; i < audio.Samples.Length; i++) {
                stereo[i * 2] = audio.Samples[i];
                stereo[i * 2 + 1] = audio.Samples[i];
            }
            return stereo;
        }

        static float[] Mix(float[] left, float[] right) {
            var length = Math.Max(left.Length, right.Length);
            var mixed = new float[length];
            for (var i = 0; i < length; i++) {
                var leftSample = i < left.Length ? left[i] : 0f;
                var rightSample = i < right.Length ? right[i] : 0f;
                mixed[i] = leftSample + rightSample;
            }
            return mixed;
        }

        static float[] Subtract(float[] left, float[] right) {
            var length = Math.Max(left.Length, right.Length);
            var difference = new float[length];
            for (var i = 0; i < length; i++) {
                var leftSample = i < left.Length ? left[i] : 0f;
                var rightSample = i < right.Length ? right[i] : 0f;
                difference[i] = leftSample - rightSample;
            }
            return difference;
        }

        static float CalculateRms(float[] samples) {
            if (samples.Length == 0) {
                return 0f;
            }
            double total = 0;
            for (var i = 0; i < samples.Length; i++) {
                total += samples[i] * samples[i];
            }
            return (float)Math.Sqrt(total / samples.Length);
        }

        static float CalculatePeak(float[] samples) {
            var peak = 0f;
            for (var i = 0; i < samples.Length; i++) {
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            return peak;
        }

        readonly record struct AudioData(int Channels, float[] Samples);

        static string GetArgumentValue(IReadOnlyList<string> args, string key) {
            for (var i = 0; i < args.Count - 1; i++) {
                if (string.Equals(args[i], key, StringComparison.Ordinal)) {
                    return args[i + 1];
                }
            }
            throw new InvalidOperationException($"Missing argument {key}");
        }

        static BatchRequestManifest LoadBatchManifest(IReadOnlyList<string> args) {
            var manifestPath = GetArgumentValue(args, "--request-manifest");
            return System.Text.Json.JsonSerializer.Deserialize<BatchRequestManifest>(File.ReadAllText(manifestPath))
                ?? throw new InvalidOperationException("The batch request manifest could not be read.");
        }

        static void AppendProgressEvent(string progressPath, string eventType, string relativePath, string error = "") {
            Directory.CreateDirectory(Path.GetDirectoryName(progressPath)!);
            using var writer = new StreamWriter(progressPath, append: true);
            writer.WriteLine(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> {
                ["event_type"] = eventType,
                ["relative_path"] = relativePath,
                ["error"] = error,
            }));
        }

        sealed class StubProcessRunner : IExternalProcessRunner {
            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var manifest = LoadBatchManifest(request.Arguments);
                foreach (var item in manifest.Items) {
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                    File.Copy(item.SourceWav, item.TargetWav, overwrite: true);
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                }
                return Task.FromResult(new ProcessExecutionResult {
                    ExitCode = 0,
                    StandardOutput = "ok",
                });
            }
        }

        sealed class ScaledCopyProcessRunner : IExternalProcessRunner {
            readonly float gain;

            public ScaledCopyProcessRunner(float gain) {
                this.gain = gain;
            }

            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var manifest = LoadBatchManifest(request.Arguments);
                foreach (var item in manifest.Items) {
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                    using var reader = new AudioFileReader(item.SourceWav);
                    WaveFileWriter.CreateWaveFile16(
                        item.TargetWav,
                        new VolumeSampleProvider(reader) {
                            Volume = gain,
                        });
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                }
                return Task.FromResult(new ProcessExecutionResult {
                    ExitCode = 0,
                    StandardOutput = "ok",
                });
            }
        }

        sealed class StubRuntimeResolver : IRvcRuntimeResolver {
            readonly RvcRuntimeInfo runtimeInfo;

            public StubRuntimeResolver(string tempRoot) {
                runtimeInfo = new RvcRuntimeInfo {
                    VendorSource = tempRoot,
                    PythonExePath = "python.exe",
                    HubertPath = Path.Combine(tempRoot, "hubert_base.pt"),
                    RmvpePath = Path.Combine(tempRoot, "rmvpe.pt"),
                    WeightRoot = Path.Combine(tempRoot, "weights"),
                    IndexRoot = Path.Combine(tempRoot, "logs"),
                    HelperScriptPath = Path.Combine(tempRoot, "run-rvc-infer.py"),
                    BatchHelperScriptPath = Path.Combine(tempRoot, "run-rvc-batch-infer.py"),
                    ScratchRoot = Path.Combine(tempRoot, "scratch"),
                };
            }

            public IReadOnlyList<RvcModelInfo> ListModels() => Array.Empty<RvcModelInfo>();
            public string? ResolveModelPath(string? value) => value;
            public string? TryResolveModelDisplayName(string? value) => value;
            public string? TryResolveWeightsDirectory() => runtimeInfo.WeightRoot;
            public string? TryResolveModelIndex(string modelPath) => null;
            public RvcRuntimeInfo ResolveRuntime() => runtimeInfo;
            public IReadOnlyList<string> GetRootCandidates() => Array.Empty<string>();
        }

        sealed class StubFfmpegLocator : IFfmpegLocator {
            readonly string? path;

            public StubFfmpegLocator(string? path) {
                this.path = path;
            }

            public string? TryResolve() => path;
        }

        sealed class BatchRequestManifest {
            [JsonPropertyName("progress_jsonl_path")]
            public string ProgressJsonlPath { get; set; } = string.Empty;

            [JsonPropertyName("items")]
            public List<BatchRequestItem> Items { get; set; } = new();
        }

        sealed class BatchRequestItem {
            [JsonPropertyName("relative_path")]
            public string RelativePath { get; set; } = string.Empty;

            [JsonPropertyName("source_wav")]
            public string SourceWav { get; set; } = string.Empty;

            [JsonPropertyName("target_wav")]
            public string TargetWav { get; set; } = string.Empty;
        }
    }
}
