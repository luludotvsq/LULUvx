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
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerProofOfConceptTest : IDisposable {
        readonly string tempRoot;

        public PersonalSingerProofOfConceptTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-poc-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public async Task RunAsyncBuildsRegistersAndResumesWithoutReconversion() {
            var sourceSingerRoot = CreateSourceSingerRoot();
            var modelPath = Path.Combine(tempRoot, "weights", "voice.pth");
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            File.WriteAllText(modelPath, "model");

            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "SessionStore"));
            var runtimeResolver = new StubRuntimeResolver(tempRoot);
            var processRunner = new StubProcessRunner();
            var setupPaths = new StubSingerSetupPaths(Path.Combine(tempRoot, "SingerSetup"), Path.Combine(tempRoot, "InstalledSingers"));
            var poc = new PersonalSingerProofOfConcept(
                sessionStore: sessionStore,
                batchConverter: new RvcBatchConverter(
                    processRunner: processRunner,
                    runtimeResolver: runtimeResolver,
                    ffmpegLocator: new StubFfmpegLocator(null)),
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);

            var first = await poc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            });

            Assert.Equal(2, first.ConvertedItems.Count);
            Assert.All(first.ConvertedItems, item => Assert.Equal("completed", item.Status));
            Assert.True(Directory.Exists(first.PackagePath));
            Assert.True(Directory.Exists(first.InstalledSingerPath));
            Assert.True(first.Session.HasCheckpoint(SingerSetupCheckpointNames.PackageBaseCopied));
            Assert.True(first.Session.HasCheckpoint(SingerSetupCheckpointNames.ConversionManifestCreated));
            Assert.True(first.Session.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted));
            Assert.True(first.Session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered));
            Assert.Contains("name=Test Singer", File.ReadAllText(Path.Combine(first.InstalledSingerPath, "character.txt")));
            Assert.Single(processRunner.Requests);

            var second = await poc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SessionId = first.Session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = true,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            });

            Assert.Single(processRunner.Requests);
            Assert.Equal(first.InstalledSingerPath, second.InstalledSingerPath);
            Assert.True(second.Session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered));
        }

        [Fact]
        public async Task RunAsyncLeavesSessionCleanWhenCanceledMidBuild() {
            var sourceSingerRoot = CreateSourceSingerRoot();
            var modelPath = Path.Combine(tempRoot, "weights", "voice.pth");
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            File.WriteAllText(modelPath, "model");

            var sessionStore = new SingerSetupSessionStore(Path.Combine(tempRoot, "SessionStore"));
            var runtimeResolver = new StubRuntimeResolver(tempRoot);
            var processRunner = new CancelableProcessRunner();
            var setupPaths = new StubSingerSetupPaths(Path.Combine(tempRoot, "SingerSetup"), Path.Combine(tempRoot, "InstalledSingers"));
            var session = sessionStore.CreateSession();
            using var cancellation = new CancellationTokenSource();
            var poc = new PersonalSingerProofOfConcept(
                sessionStore: sessionStore,
                batchConverter: new RvcBatchConverter(
                    processRunner: processRunner,
                    runtimeResolver: runtimeResolver,
                    ffmpegLocator: new StubFfmpegLocator(null)),
                runtimeResolver: runtimeResolver,
                setupPaths: setupPaths);

            var task = poc.RunAsync(new PersonalSingerProofOfConceptRequest {
                SessionId = session.SessionId,
                SingerName = "Test Singer",
                ModelPath = modelPath,
                SourceSingerRoot = sourceSingerRoot,
                RegisterSinger = false,
                MaxPerTopLevelDirectory = 1,
                TotalSampleLimit = 2,
            }, cancellation.Token);

            Assert.True(SpinWait.SpinUntil(() => processRunner.StartedSecondItem, TimeSpan.FromSeconds(2)));
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await task);

            var savedSession = sessionStore.TryLoad(session.SessionId);
            Assert.NotNull(savedSession);
            Assert.Equal(string.Empty, savedSession!.LastError);
            Assert.True(savedSession.HasCheckpoint(SingerSetupCheckpointNames.PackageBaseCopied));
            Assert.True(savedSession.HasCheckpoint(SingerSetupCheckpointNames.ConversionManifestCreated));
            Assert.False(savedSession.HasCheckpoint(SingerSetupCheckpointNames.RepresentativeSubsetConverted));
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        string CreateSourceSingerRoot() {
            var root = Path.Combine(tempRoot, "SourceSinger");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "character.txt"), "name=LULU");
            File.WriteAllText(Path.Combine(root, "oto.ini"), string.Empty);
            File.WriteAllText(Path.Combine(root, "character.yaml"), "name: LULU");
            File.WriteAllBytes(Path.Combine(root, "portrait.jpg"), new byte[] { 1, 2, 3, 4 });
            WriteWave(Path.Combine(root, "A3", "a.wav"), 44100);
            WriteWave(Path.Combine(root, "Power", "b.wav"), 44100);
            WriteWave(Path.Combine(root, "Whisper", "c.wav"), 44100);
            return root;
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
                var manifest = LoadBatchManifest(request.Arguments);
                foreach (var item in manifest.Items) {
                    AppendProgressEvent(manifest.ProgressJsonlPath, "started", item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.TargetWav)!);
                    File.Copy(item.SourceWav, item.TargetWav, overwrite: true);
                    AppendProgressEvent(manifest.ProgressJsonlPath, "completed", item.RelativePath);
                }
                return Task.FromResult(new ProcessExecutionResult { ExitCode = 0 });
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
            }

            public string? TryResolve() => path;
        }

        sealed class StubSingerSetupPaths : ISingerSetupPaths {
            readonly string bundledSingerRoot;

            public StubSingerSetupPaths(string setupDataRoot, string installedSingerRoot, string bundledSingerRoot = "") {
                SetupDataRoot = setupDataRoot;
                InstalledSingerRoot = installedSingerRoot;
                this.bundledSingerRoot = bundledSingerRoot;
            }

            public string SetupDataRoot { get; }
            public string InstalledSingerRoot { get; }

            public string GetBundledSingerPath(string singerId) => bundledSingerRoot;
        }

        sealed class CancelableProcessRunner : IExternalProcessRunner {
            public bool StartedSecondItem { get; private set; }

            public async Task<ProcessExecutionResult> RunAsync(
                ProcessExecutionRequest request,
                CancellationToken cancellationToken = default) {
                var manifest = LoadBatchManifest(request.Arguments);
                if (manifest.Items.Count == 0) {
                    return new ProcessExecutionResult { ExitCode = 0 };
                }
                AppendProgressEvent(manifest.ProgressJsonlPath, "started", manifest.Items[0].RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(manifest.Items[0].TargetWav)!);
                File.Copy(manifest.Items[0].SourceWav, manifest.Items[0].TargetWav, overwrite: true);
                AppendProgressEvent(manifest.ProgressJsonlPath, "completed", manifest.Items[0].RelativePath);
                if (manifest.Items.Count == 1) {
                    return new ProcessExecutionResult { ExitCode = 0 };
                }
                AppendProgressEvent(manifest.ProgressJsonlPath, "started", manifest.Items[1].RelativePath);
                StartedSecondItem = true;
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new ProcessExecutionResult { ExitCode = 0 };
            }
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
