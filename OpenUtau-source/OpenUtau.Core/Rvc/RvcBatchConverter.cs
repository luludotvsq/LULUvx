using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Newtonsoft.Json;
using OpenUtau.Core.Platform;

namespace OpenUtau.Core.Rvc {
    public sealed class RvcBatchConversionItem {
        public string RelativePath { get; set; } = string.Empty;
        public string SourceWav { get; set; } = string.Empty;
        public string TargetWav { get; set; } = string.Empty;
        public string Status { get; set; } = "pending";
        public string Error { get; set; } = string.Empty;
        public int SampleRateIn { get; set; }
        public int SampleRateOut { get; set; }
        public double DurationInMs { get; set; }
        public double DurationOutMs { get; set; }
    }

    public sealed class RvcBatchConversionRequest {
        public string ModelPath { get; init; } = string.Empty;
        public string ManifestPath { get; init; } = string.Empty;
        public string WorkingDirectory { get; init; } = string.Empty;
        public IReadOnlyList<RvcBatchConversionItem> Items { get; init; } = Array.Empty<RvcBatchConversionItem>();
        public bool SkipCompleted { get; init; } = true;
    }

    public sealed class RvcBatchConversionResult {
        public IReadOnlyList<RvcBatchConversionItem> Items { get; init; } = Array.Empty<RvcBatchConversionItem>();
        public int CompletedCount { get; init; }
        public int FailedCount { get; init; }
        public int SkippedCount { get; init; }
    }

    public sealed class RvcBatchConversionProgress {
        public int CompletedCount { get; init; }
        public int FailedCount { get; init; }
        public int TotalCount { get; init; }
        public string CurrentItemLabel { get; init; } = string.Empty;
    }

    sealed class RvcBatchHelperManifest {
        [JsonProperty("model_path")]
        public string ModelPath { get; set; } = string.Empty;

        [JsonProperty("hubert_path")]
        public string HubertPath { get; set; } = string.Empty;

        [JsonProperty("rmvpe_root")]
        public string RmvpeRoot { get; set; } = string.Empty;

        [JsonProperty("weight_root")]
        public string WeightRoot { get; set; } = string.Empty;

        [JsonProperty("index_root")]
        public string IndexRoot { get; set; } = string.Empty;

        [JsonProperty("scratch_root")]
        public string ScratchRoot { get; set; } = string.Empty;

        [JsonProperty("progress_jsonl_path")]
        public string ProgressJsonlPath { get; set; } = string.Empty;

        [JsonProperty("index_file")]
        public string? IndexFile { get; set; }

        [JsonProperty("sid")]
        public int Sid { get; set; }

        [JsonProperty("f0_method")]
        public string F0Method { get; set; } = "rmvpe";

        [JsonProperty("f0_up_key")]
        public int F0UpKey { get; set; }

        [JsonProperty("items")]
        public List<RvcBatchHelperItem> Items { get; set; } = new();
    }

    sealed class RvcBatchHelperItem {
        [JsonProperty("relative_path")]
        public string RelativePath { get; set; } = string.Empty;

        [JsonProperty("source_wav")]
        public string SourceWav { get; set; } = string.Empty;

        [JsonProperty("target_wav")]
        public string TargetWav { get; set; } = string.Empty;
    }

    sealed class RvcBatchProgressEvent {
        [JsonProperty("event_type")]
        public string EventType { get; set; } = string.Empty;

        [JsonProperty("relative_path")]
        public string RelativePath { get; set; } = string.Empty;

        [JsonProperty("error")]
        public string Error { get; set; } = string.Empty;
    }

    public sealed class RvcBatchConverter {
        static readonly TimeSpan pollInterval = TimeSpan.FromMilliseconds(200);

        readonly IExternalProcessRunner processRunner;
        readonly IRvcRuntimeResolver runtimeResolver;
        readonly IFfmpegLocator ffmpegLocator;

        public RvcBatchConverter(
            IExternalProcessRunner? processRunner = null,
            IRvcRuntimeResolver? runtimeResolver = null,
            IFfmpegLocator? ffmpegLocator = null) {
            this.processRunner = processRunner ?? new SystemExternalProcessRunner();
            this.runtimeResolver = runtimeResolver ?? RvcRuntimeLocator.Resolver;
            this.ffmpegLocator = ffmpegLocator ?? new FfmpegLocator();
        }

        public async Task<RvcBatchConversionResult> ConvertAsync(
            RvcBatchConversionRequest request,
            CancellationToken cancellationToken = default,
            IProgress<RvcBatchConversionProgress>? progress = null) {
            if (string.IsNullOrWhiteSpace(request.ModelPath)) {
                throw new ArgumentException("A model path is required.", nameof(request));
            }
            if (request.Items.Count == 0) {
                return new RvcBatchConversionResult();
            }

            var runtime = runtimeResolver.ResolveRuntime();
            Directory.CreateDirectory(request.WorkingDirectory);
            if (!string.IsNullOrWhiteSpace(request.ManifestPath)) {
                Directory.CreateDirectory(Path.GetDirectoryName(request.ManifestPath)!);
            }

            var itemsToConvert = PrepareItemsForBatch(request);
            PersistManifest(request);
            progress?.Report(BuildProgress(request.Items));

            if (itemsToConvert.Count == 0) {
                progress?.Report(BuildProgress(request.Items, currentItemLabel: string.Empty));
                return BuildResult(request.Items);
            }

            var batchScratchRoot = Path.Combine(request.WorkingDirectory, "batch-scratch");
            Directory.CreateDirectory(batchScratchRoot);
            var batchManifestPath = Path.Combine(request.WorkingDirectory, "batch-request.json");
            var batchProgressPath = Path.Combine(request.WorkingDirectory, "batch-progress.jsonl");
            TryDeleteFile(batchProgressPath);
            WriteBatchManifest(
                runtime,
                request.ModelPath,
                itemsToConvert,
                batchManifestPath,
                batchScratchRoot,
                batchProgressPath);

            ProcessExecutionResult processResult;
            long progressOffset = 0;
            try {
                var processTask = processRunner.RunAsync(new ProcessExecutionRequest {
                    FileName = runtime.PythonExePath,
                    WorkingDirectory = runtime.VendorSource,
                    Arguments = BuildArguments(runtime, batchManifestPath),
                    EnvironmentVariables = new Dictionary<string, string?> {
                        ["TEMP"] = batchScratchRoot,
                    },
                    Timeout = TimeSpan.FromHours(4),
                }, cancellationToken);

                while (!processTask.IsCompleted) {
                    cancellationToken.ThrowIfCancellationRequested();
                    progressOffset = await DrainProgressEventsAsync(
                        request,
                        batchProgressPath,
                        progressOffset,
                        cancellationToken,
                        progress);
                    await Task.WhenAny(processTask, Task.Delay(pollInterval));
                }

                processResult = await processTask;
                progressOffset = await DrainProgressEventsAsync(
                    request,
                    batchProgressPath,
                    progressOffset,
                    cancellationToken,
                    progress);
            } catch (OperationCanceledException) {
                ResetRunningItemsToPending(request.Items);
                PersistManifest(request);
                progress?.Report(BuildProgress(request.Items));
                throw;
            }

            if (processResult.TimedOut || processResult.ExitCode != 0) {
                var fatalError = BuildFailureMessage(processResult);
                var runningItem = request.Items.FirstOrDefault(item =>
                    string.Equals(item.Status, "running", StringComparison.OrdinalIgnoreCase));
                if (runningItem != null) {
                    runningItem.Status = "failed";
                    runningItem.Error = fatalError;
                    TryDeleteIncompleteOutput(runningItem.TargetWav);
                    PersistManifest(request);
                    progress?.Report(BuildProgress(request.Items));
                } else if (!request.Items.Any(item =>
                    string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase))) {
                    throw new InvalidOperationException(fatalError);
                }
            }

            progress?.Report(BuildProgress(request.Items, currentItemLabel: string.Empty));
            return BuildResult(request.Items);
        }

        List<RvcBatchConversionItem> PrepareItemsForBatch(RvcBatchConversionRequest request) {
            var itemsToConvert = new List<RvcBatchConversionItem>();
            foreach (var item in request.Items) {
                if (request.SkipCompleted &&
                    string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(item.TargetWav)) {
                    if (File.Exists(item.SourceWav) && item.SampleRateIn <= 0) {
                        CaptureWaveStats(item.SourceWav, out var completedInputRate, out var completedInputDurationMs);
                        item.SampleRateIn = completedInputRate;
                        item.DurationInMs = completedInputDurationMs;
                    }
                    continue;
                }

                if (!File.Exists(item.SourceWav)) {
                    item.Status = "failed";
                    item.Error = $"Missing source file: {item.SourceWav}";
                    item.SampleRateOut = 0;
                    item.DurationOutMs = 0;
                    continue;
                }

                if (string.Equals(item.Status, "running", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) && !File.Exists(item.TargetWav)) {
                    item.Status = "pending";
                    item.Error = string.Empty;
                    item.SampleRateOut = 0;
                    item.DurationOutMs = 0;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                CaptureWaveStats(item.SourceWav, out var inputSampleRate, out var inputDurationMs);
                item.SampleRateIn = inputSampleRate;
                item.DurationInMs = inputDurationMs;
                itemsToConvert.Add(item);
            }
            return itemsToConvert;
        }

        void WriteBatchManifest(
            RvcRuntimeInfo runtime,
            string modelPath,
            IReadOnlyList<RvcBatchConversionItem> items,
            string batchManifestPath,
            string batchScratchRoot,
            string batchProgressPath) {
            var manifest = new RvcBatchHelperManifest {
                ModelPath = modelPath,
                HubertPath = runtime.HubertPath,
                RmvpeRoot = Path.GetDirectoryName(runtime.RmvpePath) ?? runtime.VendorSource,
                WeightRoot = runtime.WeightRoot,
                IndexRoot = runtime.IndexRoot,
                ScratchRoot = batchScratchRoot,
                ProgressJsonlPath = batchProgressPath,
                IndexFile = runtimeResolver.TryResolveModelIndex(modelPath),
                Items = items.Select(item => new RvcBatchHelperItem {
                    RelativePath = item.RelativePath,
                    SourceWav = item.SourceWav,
                    TargetWav = item.TargetWav,
                }).ToList(),
            };
            File.WriteAllText(batchManifestPath, JsonConvert.SerializeObject(manifest, Formatting.Indented));
        }

        async Task<long> DrainProgressEventsAsync(
            RvcBatchConversionRequest request,
            string progressJsonlPath,
            long startOffset,
            CancellationToken cancellationToken,
            IProgress<RvcBatchConversionProgress>? progress) {
            if (!File.Exists(progressJsonlPath)) {
                return startOffset;
            }

            using var stream = new FileStream(
                progressJsonlPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(startOffset, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            while (!reader.EndOfStream) {
                cancellationToken.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(line)) {
                    continue;
                }

                var batchEvent = JsonConvert.DeserializeObject<RvcBatchProgressEvent>(line);
                if (batchEvent == null) {
                    continue;
                }

                await ApplyProgressEventAsync(request, batchEvent, cancellationToken);
                PersistManifest(request);
                progress?.Report(BuildProgress(request.Items));
            }
            return stream.Position;
        }

        async Task ApplyProgressEventAsync(
            RvcBatchConversionRequest request,
            RvcBatchProgressEvent batchEvent,
            CancellationToken cancellationToken) {
            var item = request.Items.FirstOrDefault(candidate =>
                string.Equals(candidate.RelativePath, batchEvent.RelativePath, StringComparison.OrdinalIgnoreCase));
            if (item == null) {
                return;
            }

            switch (batchEvent.EventType) {
                case "started":
                    item.Status = "running";
                    item.Error = string.Empty;
                    break;
                case "completed":
                    await FinalizeCompletedItemAsync(request.WorkingDirectory, item, cancellationToken);
                    break;
                case "failed":
                    item.Status = "failed";
                    item.Error = string.IsNullOrWhiteSpace(batchEvent.Error)
                        ? $"RVC conversion failed for {item.RelativePath}."
                        : batchEvent.Error;
                    item.SampleRateOut = 0;
                    item.DurationOutMs = 0;
                    TryDeleteIncompleteOutput(item.TargetWav);
                    break;
            }
        }

        async Task FinalizeCompletedItemAsync(
            string workingDirectory,
            RvcBatchConversionItem item,
            CancellationToken cancellationToken) {
            if (!File.Exists(item.TargetWav)) {
                item.Status = "failed";
                item.Error = $"RVC conversion finished without creating {item.TargetWav}.";
                item.SampleRateOut = 0;
                item.DurationOutMs = 0;
                return;
            }

            try {
                var normalizeRoot = Path.Combine(workingDirectory, "normalize", Sanitize(item.RelativePath));
                Directory.CreateDirectory(normalizeRoot);
                await NormalizeOutputSampleRateAsync(
                    item.TargetWav,
                    item.SampleRateIn,
                    normalizeRoot,
                    cancellationToken);
                CaptureWaveStats(item.TargetWav, out var outputRate, out var outputDurationMs);
                item.SampleRateOut = outputRate;
                item.DurationOutMs = outputDurationMs;
                item.Status = "completed";
                item.Error = string.Empty;
            } catch (Exception e) {
                item.Status = "failed";
                item.Error = e.Message;
                item.SampleRateOut = 0;
                item.DurationOutMs = 0;
                TryDeleteIncompleteOutput(item.TargetWav);
            }
        }

        void PersistManifest(RvcBatchConversionRequest request) {
            if (string.IsNullOrWhiteSpace(request.ManifestPath)) {
                return;
            }
            File.WriteAllText(
                request.ManifestPath,
                JsonConvert.SerializeObject(request.Items, Formatting.Indented));
        }

        static RvcBatchConversionResult BuildResult(IReadOnlyList<RvcBatchConversionItem> items) {
            return new RvcBatchConversionResult {
                Items = items,
                CompletedCount = items.Count(item =>
                    string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase)),
                FailedCount = items.Count(item =>
                    string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase)),
                SkippedCount = items.Count(item =>
                    string.Equals(item.Status, "skipped", StringComparison.OrdinalIgnoreCase)),
            };
        }

        static RvcBatchConversionProgress BuildProgress(
            IReadOnlyList<RvcBatchConversionItem> items,
            string? currentItemLabel = null) {
            return new RvcBatchConversionProgress {
                CompletedCount = items.Count(item =>
                    string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase)),
                FailedCount = items.Count(item =>
                    string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase)),
                TotalCount = items.Count,
                CurrentItemLabel = currentItemLabel ??
                    items.FirstOrDefault(item =>
                        string.Equals(item.Status, "running", StringComparison.OrdinalIgnoreCase))
                    ?.RelativePath ??
                    items.FirstOrDefault(item =>
                        !string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.Status, "skipped", StringComparison.OrdinalIgnoreCase))
                    ?.RelativePath ??
                    string.Empty,
            };
        }

        IReadOnlyList<string> BuildArguments(RvcRuntimeInfo runtime, string batchManifestPath) {
            return new[] {
                runtime.BatchHelperScriptPath,
                "--vendor-source",
                runtime.VendorSource,
                "--request-manifest",
                batchManifestPath,
            };
        }

        static string BuildFailureMessage(ProcessExecutionResult result) {
            if (!string.IsNullOrWhiteSpace(result.StandardError)) {
                return result.StandardError;
            }
            if (!string.IsNullOrWhiteSpace(result.StandardOutput)) {
                return result.StandardOutput;
            }
            return $"RVC conversion failed with exit code {result.ExitCode}.";
        }

        async Task NormalizeOutputSampleRateAsync(
            string targetWav,
            int expectedSampleRate,
            string workingDirectory,
            CancellationToken cancellationToken) {
            CaptureWaveStats(targetWav, out var actualSampleRate, out _);
            if (actualSampleRate == expectedSampleRate) {
                return;
            }

            var ffmpegPath = ffmpegLocator.TryResolve();
            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath)) {
                throw new InvalidOperationException(
                    $"Converted sample rate was {actualSampleRate} Hz instead of {expectedSampleRate} Hz, and ffmpeg could not be resolved.");
            }

            var normalizedPath = Path.Combine(
                workingDirectory,
                $"{Path.GetFileNameWithoutExtension(targetWav)}.normalized.wav");
            if (File.Exists(normalizedPath)) {
                File.Delete(normalizedPath);
            }

            var processResult = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = ffmpegPath,
                WorkingDirectory = workingDirectory,
                Arguments = BuildResampleArguments(targetWav, normalizedPath, expectedSampleRate),
                Timeout = TimeSpan.FromMinutes(5),
            }, cancellationToken);

            if (processResult.TimedOut || processResult.ExitCode != 0 || !File.Exists(normalizedPath)) {
                throw new InvalidOperationException(
                    BuildResampleFailureMessage(expectedSampleRate, actualSampleRate, processResult));
            }

            File.Copy(normalizedPath, targetWav, overwrite: true);
            File.Delete(normalizedPath);

            CaptureWaveStats(targetWav, out var normalizedSampleRate, out _);
            if (normalizedSampleRate != expectedSampleRate) {
                throw new InvalidOperationException(
                    $"Converted sample rate remained {normalizedSampleRate} Hz after normalization. Expected {expectedSampleRate} Hz.");
            }
        }

        static IReadOnlyList<string> BuildResampleArguments(
            string inputWav,
            string outputWav,
            int expectedSampleRate) {
            return new[] {
                "-y",
                "-i",
                inputWav,
                "-ar",
                expectedSampleRate.ToString(),
                "-acodec",
                "pcm_s16le",
                outputWav,
            };
        }

        static string BuildResampleFailureMessage(
            int expectedSampleRate,
            int actualSampleRate,
            ProcessExecutionResult result) {
            if (!string.IsNullOrWhiteSpace(result.StandardError)) {
                return result.StandardError;
            }
            return
                $"Converted sample rate was {actualSampleRate} Hz instead of {expectedSampleRate} Hz and ffmpeg normalization failed with exit code {result.ExitCode}.";
        }

        static void CaptureWaveStats(string path, out int sampleRate, out double durationMs) {
            using var reader = new WaveFileReader(path);
            sampleRate = reader.WaveFormat.SampleRate;
            durationMs = reader.TotalTime.TotalMilliseconds;
        }

        static string Sanitize(string value) {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Concat(value.Select(ch => invalid.Contains(ch) ? '_' : ch));
        }

        static void ResetRunningItemsToPending(IReadOnlyList<RvcBatchConversionItem> items) {
            foreach (var item in items.Where(item =>
                string.Equals(item.Status, "running", StringComparison.OrdinalIgnoreCase))) {
                item.Status = "pending";
                item.Error = string.Empty;
                item.SampleRateOut = 0;
                item.DurationOutMs = 0;
                TryDeleteIncompleteOutput(item.TargetWav);
            }
        }

        static void TryDeleteIncompleteOutput(string path) {
            try {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) {
                    File.Delete(path);
                }
            } catch {
            }
        }

        static void TryDeleteFile(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            try {
                if (File.Exists(path)) {
                    File.Delete(path);
                }
            } catch {
            }
        }
    }
}
