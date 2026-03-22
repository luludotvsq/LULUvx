using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Format;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core.Rvc {
    // Deprecated product path note:
    // This live per-track RVC post-processor is frozen as a reference implementation.
    // Future work should extract any reusable pieces into an offline singer-generation
    // pipeline instead of extending playback or export-time conversion.
    static class RvcTrackPostProcessor {
        public static bool ProjectUsesTrackRvc(UProject project, int trackNo = -1) {
            return GetTrackIndexes(project, trackNo)
                .Any(index => !string.IsNullOrWhiteSpace(project.tracks[index].RendererSettings?.rvcModel));
        }

        public static List<ISignalSource?> RenderTrackSignals(
            UProject project,
            int startTick,
            int endTick,
            int trackNo,
            TaskScheduler uiScheduler,
            ref CancellationTokenSource cancellation) {
            var engine = new Render.RenderEngine(project, startTick: startTick, endTick: endTick, trackNo: trackNo);
            var trackMixes = engine.RenderTracks(uiScheduler, ref cancellation);
            var token = cancellation?.Token ?? CancellationToken.None;
            var signals = new List<ISignalSource?>(project.tracks.Count);
            for (var i = 0; i < project.tracks.Count; i++) {
                token.ThrowIfCancellationRequested();
                if (trackNo != -1 && trackNo != i) {
                    signals.Add(null);
                    continue;
                }
                var mix = i < trackMixes.Count ? trackMixes[i] : null;
                if (mix == null) {
                    signals.Add(null);
                    continue;
                }
                var modelPath = RvcRuntimeLocator.ResolveModelPath(project.tracks[i].RendererSettings?.rvcModel);
                if (modelPath == null) {
                    signals.Add(mix);
                } else {
                    signals.Add(ConvertTrackMix(project, i, mix, modelPath, token));
                }
            }
            return signals;
        }

        public static Tuple<MasterAdapter, List<Fader>> BuildPlaybackMix(
            UProject project,
            IReadOnlyList<ISignalSource?> trackSignals,
            int startTick) {
            var faders = CreateTrackFaders(project, trackSignals);
            var master = new MasterAdapter(new WaveMix(faders));
            var startMs = project.timeAxis.TickPosToMsPos(startTick);
            master.SetPosition((int)(startMs * 44100 / 1000) * 2);
            return Tuple.Create(master, faders);
        }

        public static WaveMix BuildProjectMixdown(UProject project, IReadOnlyList<ISignalSource?> trackSignals) {
            return new WaveMix(CreateTrackFaders(project, trackSignals));
        }

        static List<Fader> CreateTrackFaders(UProject project, IReadOnlyList<ISignalSource?> trackSignals) {
            var faders = new List<Fader>();
            for (var i = 0; i < project.tracks.Count; i++) {
                if (i >= trackSignals.Count || trackSignals[i] == null) {
                    continue;
                }
                var fader = new Fader(trackSignals[i]!);
                fader.Scale = PlaybackManager.DecibelToVolume(project.tracks[i].Muted ? -24 : project.tracks[i].Volume);
                fader.Pan = (float)project.tracks[i].Pan;
                fader.SetScaleToTarget();
                faders.Add(fader);
            }
            return faders;
        }

        static ISignalSource ConvertTrackMix(
            UProject project,
            int trackNo,
            WaveMix mix,
            string modelPath,
            CancellationToken cancellationToken) {
            var runtime = RvcRuntimeLocator.ResolveRuntime();
            var track = project.tracks[trackNo];
            var slug = $"{Sanitize(track.TrackName)}-{track.TrackNo}-{Guid.NewGuid():N}";
            var scratchDir = Path.Combine(runtime.ScratchRoot, slug);
            Directory.CreateDirectory(scratchDir);
            var inputWav = Path.Combine(scratchDir, "input.wav");
            var outputWav = Path.Combine(scratchDir, "output.wav");
            var resultJson = Path.Combine(scratchDir, "result.json");
            try {
                cancellationToken.ThrowIfCancellationRequested();
                WaveFileWriter.CreateWaveFile16(inputWav, new ExportAdapter(mix).ToMono(1, 0));
                RunInference(runtime, inputWav, outputWav, resultJson, modelPath, cancellationToken);
                using var waveStream = Wave.OpenFile(outputWav);
                var samples = Wave.GetStereoSamples(waveStream);
                var durationMs = samples.Length / 2.0 / 44100.0 * 1000.0;
                var source = new WaveSource(0, durationMs, 0, 2);
                source.SetSamples(samples);
                return source;
            } finally {
                TryDeleteDirectory(scratchDir);
            }
        }

        static void RunInference(
            RvcRuntimeInfo runtime,
            string inputWav,
            string outputWav,
            string resultJson,
            string modelPath,
            CancellationToken cancellationToken) {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo(runtime.PythonExePath) {
                UseShellExecute = false,
                RedirectStandardError = false,
                RedirectStandardOutput = false,
                CreateNoWindow = true,
                WorkingDirectory = runtime.VendorSource,
            };
            process.StartInfo.ArgumentList.Add(runtime.HelperScriptPath);
            process.StartInfo.ArgumentList.Add("--vendor-source");
            process.StartInfo.ArgumentList.Add(runtime.VendorSource);
            process.StartInfo.ArgumentList.Add("--input-wav");
            process.StartInfo.ArgumentList.Add(inputWav);
            process.StartInfo.ArgumentList.Add("--output-wav");
            process.StartInfo.ArgumentList.Add(outputWav);
            process.StartInfo.ArgumentList.Add("--model-path");
            process.StartInfo.ArgumentList.Add(modelPath);
            process.StartInfo.ArgumentList.Add("--hubert-path");
            process.StartInfo.ArgumentList.Add(runtime.HubertPath);
            process.StartInfo.ArgumentList.Add("--rmvpe-root");
            process.StartInfo.ArgumentList.Add(Path.GetDirectoryName(runtime.RmvpePath) ?? runtime.VendorSource);
            process.StartInfo.ArgumentList.Add("--weight-root");
            process.StartInfo.ArgumentList.Add(runtime.WeightRoot);
            process.StartInfo.ArgumentList.Add("--index-root");
            process.StartInfo.ArgumentList.Add(runtime.IndexRoot);
            process.StartInfo.ArgumentList.Add("--scratch-dir");
            process.StartInfo.ArgumentList.Add(Path.GetDirectoryName(resultJson) ?? runtime.ScratchRoot);
            process.StartInfo.ArgumentList.Add("--result-json");
            process.StartInfo.ArgumentList.Add(resultJson);
            var indexPath = RvcRuntimeLocator.TryResolveModelIndex(modelPath);
            if (!string.IsNullOrWhiteSpace(indexPath)) {
                process.StartInfo.ArgumentList.Add("--index-file");
                process.StartInfo.ArgumentList.Add(indexPath);
            }

            if (!process.Start()) {
                throw new InvalidOperationException("Failed to launch the RVC inference process.");
            }
            while (!process.WaitForExit(250)) {
                if (cancellationToken.IsCancellationRequested) {
                    TryKillProcess(process);
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            if (process.ExitCode != 0) {
                throw BuildInferenceException(resultJson, outputWav, modelPath);
            }
            if (!File.Exists(outputWav)) {
                throw BuildInferenceException(resultJson, outputWav, modelPath);
            }
        }

        static Exception BuildInferenceException(string resultJson, string outputWav, string modelPath) {
            if (File.Exists(resultJson)) {
                try {
                    var json = File.ReadAllText(resultJson);
                    return new InvalidOperationException(
                        $"RVC conversion failed for {Path.GetFileName(modelPath)}. Result: {json}");
                } catch (Exception e) {
                    Log.Warning(e, "Failed to read RVC result json.");
                }
            }
            return new InvalidOperationException(
                $"RVC conversion failed for {Path.GetFileName(modelPath)} and no output was produced at {outputWav}.");
        }

        static IEnumerable<int> GetTrackIndexes(UProject project, int trackNo) {
            if (trackNo != -1) {
                yield return trackNo;
                yield break;
            }
            for (var i = 0; i < project.tracks.Count; i++) {
                yield return i;
            }
        }

        static string Sanitize(string value) {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Concat(value.Select(ch => invalid.Contains(ch) ? '_' : ch));
        }

        static void TryKillProcess(Process process) {
            try {
                if (!process.HasExited) {
                    process.Kill(entireProcessTree: true);
                }
            } catch (Exception e) {
                Log.Warning(e, "Failed to stop the RVC inference process cleanly.");
            }
        }

        static void TryDeleteDirectory(string path) {
            try {
                if (Directory.Exists(path)) {
                    Directory.Delete(path, recursive: true);
                }
            } catch (Exception e) {
                Log.Warning(e, "Failed to clean temporary RVC files.");
            }
        }
    }
}
