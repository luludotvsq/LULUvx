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
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcBatchConverterTest : IDisposable {
        readonly string tempRoot;

        public RvcBatchConverterTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-rvc-batch-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public async Task ConvertAsyncResamplesOutputBackToSourceRate() {
            var sourceWav = Path.Combine(tempRoot, "input.wav");
            var targetWav = Path.Combine(tempRoot, "output.wav");
            var manifestPath = Path.Combine(tempRoot, "manifest.json");
            WriteWave(sourceWav, sampleRate: 44100);

            var processRunner = new StubProcessRunner();
            var converter = new RvcBatchConverter(
                processRunner: processRunner,
                runtimeResolver: new StubRuntimeResolver(tempRoot),
                ffmpegLocator: new StubFfmpegLocator(Path.Combine(tempRoot, "ffmpeg.exe")));

            var result = await converter.ConvertAsync(new RvcBatchConversionRequest {
                ModelPath = Path.Combine(tempRoot, "voice.pth"),
                ManifestPath = manifestPath,
                WorkingDirectory = Path.Combine(tempRoot, "work"),
                Items = new[] {
                    new RvcBatchConversionItem {
                        RelativePath = "input.wav",
                        SourceWav = sourceWav,
                        TargetWav = targetWav,
                    },
                },
            });

            Assert.Single(result.Items);
            Assert.Equal("completed", result.Items[0].Status);
            Assert.Equal(44100, result.Items[0].SampleRateIn);
            Assert.Equal(44100, result.Items[0].SampleRateOut);
            Assert.Equal(2, processRunner.Requests.Count);
            Assert.Equal("python.exe", Path.GetFileName(processRunner.Requests[0].FileName));
            Assert.Equal("ffmpeg.exe", Path.GetFileName(processRunner.Requests[1].FileName));
        }

        [Fact]
        public async Task ConvertAsyncFailsIfResampleIsNeededButFfmpegIsUnavailable() {
            var sourceWav = Path.Combine(tempRoot, "input.wav");
            var targetWav = Path.Combine(tempRoot, "output.wav");
            WriteWave(sourceWav, sampleRate: 44100);

            var converter = new RvcBatchConverter(
                processRunner: new StubProcessRunner(),
                runtimeResolver: new StubRuntimeResolver(tempRoot),
                ffmpegLocator: new StubFfmpegLocator(null));

            var result = await converter.ConvertAsync(new RvcBatchConversionRequest {
                ModelPath = Path.Combine(tempRoot, "voice.pth"),
                WorkingDirectory = Path.Combine(tempRoot, "work"),
                Items = new[] {
                    new RvcBatchConversionItem {
                        RelativePath = "input.wav",
                        SourceWav = sourceWav,
                        TargetWav = targetWav,
                    },
                },
            });

            Assert.Single(result.Items);
            Assert.Equal("failed", result.Items[0].Status);
            Assert.Contains("ffmpeg", result.Items[0].Error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ConvertAsyncKeepsCanceledItemResumableAndPersistsCompletedWork() {
            var sourceOne = Path.Combine(tempRoot, "input1.wav");
            var sourceTwo = Path.Combine(tempRoot, "input2.wav");
            var targetOne = Path.Combine(tempRoot, "output1.wav");
            var targetTwo = Path.Combine(tempRoot, "output2.wav");
            var manifestPath = Path.Combine(tempRoot, "manifest.json");
            WriteWave(sourceOne, sampleRate: 44100);
            WriteWave(sourceTwo, sampleRate: 44100);

            var processRunner = new CancelableProcessRunner();
            var converter = new RvcBatchConverter(
                processRunner: processRunner,
                runtimeResolver: new StubRuntimeResolver(tempRoot),
                ffmpegLocator: new StubFfmpegLocator(Path.Combine(tempRoot, "ffmpeg.exe")));
            using var cancellation = new CancellationTokenSource();

            var task = converter.ConvertAsync(new RvcBatchConversionRequest {
                ModelPath = Path.Combine(tempRoot, "voice.pth"),
                ManifestPath = manifestPath,
                WorkingDirectory = Path.Combine(tempRoot, "work"),
                Items = new[] {
                    new RvcBatchConversionItem {
                        RelativePath = "input1.wav",
                        SourceWav = sourceOne,
                        TargetWav = targetOne,
                    },
                    new RvcBatchConversionItem {
                        RelativePath = "input2.wav",
                        SourceWav = sourceTwo,
                        TargetWav = targetTwo,
                    },
                },
            }, cancellation.Token);

            Assert.True(SpinWait.SpinUntil(() => processRunner.StartedSecondItem, TimeSpan.FromSeconds(2)));
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await task);
            Assert.True(File.Exists(manifestPath));
            Assert.True(File.Exists(targetOne));
            Assert.False(File.Exists(targetTwo));

            var manifest = JsonSerializer.Deserialize<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath))
                ?? Array.Empty<RvcBatchConversionItem>();
            Assert.Equal(2, manifest.Length);
            Assert.Equal("completed", manifest[0].Status);
            Assert.Equal("pending", manifest[1].Status);
            Assert.True(string.IsNullOrWhiteSpace(manifest[1].Error));
        }

        [Fact]
        public async Task ConvertAsyncReportsPerItemProgressDuringBatchWork() {
            var sourceOne = Path.Combine(tempRoot, "input1.wav");
            var targetOne = Path.Combine(tempRoot, "output1.wav");
            var targetTwo = Path.Combine(tempRoot, "output2.wav");
            WriteWave(sourceOne, sampleRate: 44100);

            var updates = new List<RvcBatchConversionProgress>();
            var converter = new RvcBatchConverter(
                processRunner: new StubProcessRunner(),
                runtimeResolver: new StubRuntimeResolver(tempRoot),
                ffmpegLocator: new StubFfmpegLocator(Path.Combine(tempRoot, "ffmpeg.exe")));

            var result = await converter.ConvertAsync(
                new RvcBatchConversionRequest {
                    ModelPath = Path.Combine(tempRoot, "voice.pth"),
                    WorkingDirectory = Path.Combine(tempRoot, "work"),
                    Items = new[] {
                        new RvcBatchConversionItem {
                            RelativePath = "input1.wav",
                            SourceWav = sourceOne,
                            TargetWav = targetOne,
                        },
                        new RvcBatchConversionItem {
                            RelativePath = "missing.wav",
                            SourceWav = Path.Combine(tempRoot, "missing.wav"),
                            TargetWav = targetTwo,
                        },
                    },
                },
                progress: new Progress<RvcBatchConversionProgress>(update => updates.Add(update)));

            Assert.Equal(1, result.CompletedCount);
            Assert.Equal(1, result.FailedCount);
            Assert.True(updates.Count >= 3);
            Assert.Contains(updates, update =>
                update.CompletedCount == 0 &&
                update.FailedCount == 1 &&
                update.TotalCount == 2 &&
                string.Equals(update.CurrentItemLabel, "input1.wav", StringComparison.Ordinal));
            Assert.Contains(updates, update =>
                update.CompletedCount == 1 &&
                update.FailedCount == 1 &&
                update.TotalCount == 2 &&
                string.IsNullOrWhiteSpace(update.CurrentItemLabel));
            Assert.True(string.Equals(result.Items[1].Status, "failed", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ConvertAsyncWritesSnakeCaseBatchManifestForHelper() {
            var sourceWav = Path.Combine(tempRoot, "input.wav");
            var targetWav = Path.Combine(tempRoot, "output.wav");
            WriteWave(sourceWav, sampleRate: 44100);

            var processRunner = new InspectingProcessRunner();
            var converter = new RvcBatchConverter(
                processRunner: processRunner,
                runtimeResolver: new StubRuntimeResolver(tempRoot),
                ffmpegLocator: new StubFfmpegLocator(Path.Combine(tempRoot, "ffmpeg.exe")));

            await converter.ConvertAsync(new RvcBatchConversionRequest {
                ModelPath = Path.Combine(tempRoot, "voice.pth"),
                WorkingDirectory = Path.Combine(tempRoot, "work"),
                Items = new[] {
                    new RvcBatchConversionItem {
                        RelativePath = "input.wav",
                        SourceWav = sourceWav,
                        TargetWav = targetWav,
                    },
                },
            });

            Assert.NotNull(processRunner.BatchRequestJson);
            Assert.Contains("\"progress_jsonl_path\"", processRunner.BatchRequestJson, StringComparison.Ordinal);
            Assert.Contains("\"items\"", processRunner.BatchRequestJson, StringComparison.Ordinal);
            Assert.Contains("\"relative_path\"", processRunner.BatchRequestJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"ProgressJsonlPath\"", processRunner.BatchRequestJson, StringComparison.Ordinal);
            Assert.DoesNotContain("\"RelativePath\"", processRunner.BatchRequestJson, StringComparison.Ordinal);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        static void WriteWave(string path, int sampleRate) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, 16, 1));
            writer.Write(new byte[sampleRate / 10 * 2], 0, sampleRate / 10 * 2);
        }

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
            return JsonSerializer.Deserialize<BatchRequestManifest>(File.ReadAllText(manifestPath))
                ?? throw new InvalidOperationException("The batch request manifest could not be read.");
        }

        static void AppendProgressEvent(string progressPath, string eventType, string relativePath, string error = "") {
            Directory.CreateDirectory(Path.GetDirectoryName(progressPath)!);
            using var writer = new StreamWriter(progressPath, append: true);
            writer.WriteLine(JsonSerializer.Serialize(new Dictionary<string, string> {
                ["event_type"] = eventType,
                ["relative_path"] = relativePath,
                ["error"] = error,
            }));
        }

        sealed class StubProcessRunner : IExternalProcessRunner {
            public List<ProcessExecutionRequest> Requests { get; } = new();

            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                Requests.Add(request);
                var executable = Path.GetFileName(request.FileName);
                if (string.Equals(executable, "python.exe", StringComparison.OrdinalIgnoreCase)) {
                    var manifest = LoadBatchManifest(request.Arguments);
                    foreach (var item in manifest.Items) {
                        AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                        WriteWave(item.TargetWav, sampleRate: 40000);
                        AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                    }
                    return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
                }
                if (string.Equals(executable, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) {
                    var sampleRate = int.Parse(GetArgumentValue(request.Arguments, "-ar"));
                    var outputPath = request.Arguments.Last();
                    WriteWave(outputPath, sampleRate);
                    return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
                }
                throw new InvalidOperationException($"Unexpected executable: {request.FileName}");
            }
        }

        sealed class CancelableProcessRunner : IExternalProcessRunner {
            public bool StartedSecondItem { get; private set; }

            public async Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var executable = Path.GetFileName(request.FileName);
                if (string.Equals(executable, "python.exe", StringComparison.OrdinalIgnoreCase)) {
                    var manifest = LoadBatchManifest(request.Arguments);
                    if (manifest.Items.Count == 0) {
                        return new ProcessExecutionResult { ExitCode = 0 };
                    }
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", manifest.Items[0].RelativePath);
                    WriteWave(manifest.Items[0].TargetWav, sampleRate: 44100);
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", manifest.Items[0].RelativePath);
                    if (manifest.Items.Count == 1) {
                        return new ProcessExecutionResult { ExitCode = 0 };
                    }
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", manifest.Items[1].RelativePath);
                    StartedSecondItem = true;
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                if (string.Equals(executable, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) {
                    var sampleRate = int.Parse(GetArgumentValue(request.Arguments, "-ar"));
                    var outputPath = request.Arguments.Last();
                    WriteWave(outputPath, sampleRate);
                    return new ProcessExecutionResult { ExitCode = 0 };
                }
                throw new InvalidOperationException($"Unexpected executable: {request.FileName}");
            }
        }

        sealed class InspectingProcessRunner : IExternalProcessRunner {
            public string? BatchRequestJson { get; private set; }

            public Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var executable = Path.GetFileName(request.FileName);
                if (string.Equals(executable, "python.exe", StringComparison.OrdinalIgnoreCase)) {
                    var manifestPath = GetArgumentValue(request.Arguments, "--request-manifest");
                    BatchRequestJson = File.ReadAllText(manifestPath);
                    var manifest = LoadBatchManifest(request.Arguments);
                    foreach (var item in manifest.Items) {
                        AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                        WriteWave(item.TargetWav, sampleRate: 44100);
                        AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                    }
                    return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
                }
                if (string.Equals(executable, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) {
                    var outputPath = request.Arguments.Last();
                    WriteWave(outputPath, sampleRate: 44100);
                    return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
                }
                throw new InvalidOperationException($"Unexpected executable: {request.FileName}");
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
            public string? TryResolveModelDisplayName(string? value) => value == null ? null : Path.GetFileNameWithoutExtension(value);
            public string? TryResolveWeightsDirectory() => runtimeInfo.WeightRoot;
            public string? TryResolveModelIndex(string modelPath) => null;
            public RvcRuntimeInfo ResolveRuntime() => runtimeInfo;
            public IReadOnlyList<string> GetRootCandidates() => Array.Empty<string>();
        }

        sealed class StubFfmpegLocator : IFfmpegLocator {
            readonly string? path;

            public StubFfmpegLocator(string? path) {
                this.path = path;
                if (!string.IsNullOrWhiteSpace(path)) {
                    File.WriteAllText(path, string.Empty);
                }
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
