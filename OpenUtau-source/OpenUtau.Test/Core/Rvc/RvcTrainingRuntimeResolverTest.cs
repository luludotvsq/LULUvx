#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcTrainingRuntimeResolverTest : IDisposable {
        readonly string tempRoot;

        public RvcTrainingRuntimeResolverTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-rvc-training-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void ResolveRuntimeFindsTrainingScriptsAndFfmpeg() {
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "configs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "i18n"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "weights"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "logs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "logs", "mute"));
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "python.exe"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "configs", "40k.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "i18n", "en_US.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "hubert_base.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "rmvpe.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "trainset_preprocess_pipeline_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "extract_f0_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "extract_feature_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "train_nsf_sim_cache_sid_load_pretrain.py"), string.Empty);
            var ffmpegPath = Path.Combine(tempRoot, "ffmpeg.exe");
            File.WriteAllText(ffmpegPath, string.Empty);

            var resolver = new RvcTrainingRuntimeResolver(
                environment: new StubEnvironment(),
                ffmpegLocator: new StubFfmpegLocator(ffmpegPath),
                runtimeResolver: new StubRuntimeResolver(tempRoot));

            var runtime = resolver.ResolveRuntime();

            Assert.Equal(tempRoot, runtime.VendorSource);
            Assert.Equal(ffmpegPath, runtime.FfmpegPath);
            Assert.Equal(Path.Combine(tempRoot, "configs"), runtime.ConfigRoot);
            Assert.Equal(Path.Combine(tempRoot, "logs", "mute"), runtime.MuteRoot);
            Assert.Equal(Path.Combine(tempRoot, "trainset_preprocess_pipeline_print.py"), runtime.PreprocessScriptPath);
            Assert.Equal(Path.Combine(tempRoot, "extract_f0_print.py"), runtime.ExtractF0ScriptPath);
            Assert.Equal(Path.Combine(tempRoot, "extract_feature_print.py"), runtime.ExtractFeatureScriptPath);
            Assert.Equal(Path.Combine(tempRoot, "train_nsf_sim_cache_sid_load_pretrain.py"), runtime.TrainScriptPath);
        }

        [Fact]
        public void ResolveRuntimeSupportsNestedRuntimeLayoutOnMac() {
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "bin"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "configs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "i18n"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "assets"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "models", "weights"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "models", "logs", "mute"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime", "tools"));
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "bin", "python3"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "configs", "40k.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "i18n", "en_US.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "assets", "hubert_base.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "assets", "rmvpe.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "tools", "trainset_preprocess_pipeline_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "tools", "extract_f0_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "tools", "extract_feature_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "tools", "train_nsf_sim_cache_sid_load_pretrain.py"), string.Empty);
            var ffmpegPath = Path.Combine(tempRoot, "runtime", "bin", "ffmpeg");
            File.WriteAllText(ffmpegPath, string.Empty);

            var resolver = new RvcTrainingRuntimeResolver(
                environment: new StubEnvironment(ProductPlatformKind.MacOS),
                ffmpegLocator: new StubFfmpegLocator(ffmpegPath),
                runtimeResolver: new StubRuntimeResolver(tempRoot));

            var runtime = resolver.ResolveRuntime();

            Assert.Equal(Path.Combine(tempRoot, "runtime", "bin", "python3"), runtime.PythonExePath);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "configs"), runtime.ConfigRoot);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "assets", "hubert_base.pt"), runtime.HubertPath);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "assets", "rmvpe.pt"), runtime.RmvpePath);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "models", "weights"), runtime.WeightRoot);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "models", "logs"), runtime.LogRoot);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "models", "logs", "mute"), runtime.MuteRoot);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "tools", "trainset_preprocess_pipeline_print.py"), runtime.PreprocessScriptPath);
            Assert.Equal(Path.Combine(tempRoot, "runtime", "tools", "train_nsf_sim_cache_sid_load_pretrain.py"), runtime.TrainScriptPath);
        }

        [Fact]
        public void ResolveRuntimeNormalizesBrokenVendorScripts() {
            Directory.CreateDirectory(Path.Combine(tempRoot, "runtime"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "configs"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "i18n"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "logs", "mute"));
            File.WriteAllText(Path.Combine(tempRoot, "runtime", "python.exe"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "configs", "40k.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "i18n", "en_US.json"), "{}");
            File.WriteAllText(Path.Combine(tempRoot, "hubert_base.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "rmvpe.pt"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "trainset_preprocess_pipeline_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "extract_f0_print.py"), string.Empty);
            File.WriteAllText(Path.Combine(tempRoot, "extract_feature_print.py"), string.Empty);
            var trainScriptPath = Path.Combine(tempRoot, "train_nsf_sim_cache_sid_load_pretrain.py");
            File.WriteAllText(trainScriptPath, string.Join("\r\n", new[] {
                "def train():",
                "    conn = sqlite3.connect('TEMP/db:cachedb?mode=memory&cache=shared', check_same_thread=False)",
                "    cursor = conn.cursor()",
            }));
            File.WriteAllText(Path.Combine(tempRoot, "ffmpeg.exe"), string.Empty);
            var myUtilsPath = Path.Combine(tempRoot, "my_utils.py");
            File.WriteAllText(myUtilsPath, string.Join("\r\n", new[] {
                "def load_audio(file, sr, DoFormant, Quefrency, Timbre):",
                "    try:",
                "        conn = sqlite3.connect('TEMP/db:cachedb?mode=memory&cache=shared', check_same_thread=False)",
                "        cursor = conn.cursor()",
                "        cursor.execute(\"SELECT Quefrency, Timbre, DoFormant FROM formant_data\")",
                "        Quefrency, Timbre, DoFormant = cursor.fetchone()",
                "    except Exception as e:",
                "        raise RuntimeError(f\"Failed to load audio: {e}\")",
                "    conn.close()",
                "    return []",
            }));

            var resolver = new RvcTrainingRuntimeResolver(
                environment: new StubEnvironment(),
                ffmpegLocator: new StubFfmpegLocator(Path.Combine(tempRoot, "ffmpeg.exe")),
                runtimeResolver: new StubRuntimeResolver(tempRoot));

            resolver.ResolveRuntime();

            var updated = File.ReadAllText(myUtilsPath);
            Assert.DoesNotContain("TEMP/db:cachedb", updated);
            Assert.DoesNotContain("cursor.execute(\"SELECT Quefrency, Timbre, DoFormant FROM formant_data\")", updated);
            Assert.Contains("conn = None", updated);
            Assert.Contains("if conn is not None:", updated);
            var updatedTrainScript = File.ReadAllText(trainScriptPath);
            Assert.DoesNotContain("TEMP/db:cachedb", updatedTrainScript);
            Assert.Contains("sqlite3.connect(\":memory:\", check_same_thread=False)", updatedTrainScript);
            Assert.Contains("CREATE TABLE IF NOT EXISTS stop_train", updatedTrainScript);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubEnvironment : IProductEnvironment {
            public StubEnvironment(ProductPlatformKind platform = ProductPlatformKind.Windows) {
                Platform = platform;
            }

            public ProductPlatformKind Platform { get; }
            public string RootPath => tempRootValue;
            public string DataPath => tempRootValue;
            public string CachePath => tempRootValue;
            public string DependencyPath => tempRootValue;

            static string tempRootValue = Path.Combine(Path.GetTempPath(), "luluvx-rvc-training-env");
        }

        sealed class StubFfmpegLocator : IFfmpegLocator {
            readonly string path;

            public StubFfmpegLocator(string path) {
                this.path = path;
            }

            public string? TryResolve() => path;
        }

        sealed class StubRuntimeResolver : IRvcRuntimeResolver {
            readonly string root;

            public StubRuntimeResolver(string root) {
                this.root = root;
            }

            public IReadOnlyList<RvcModelInfo> ListModels() => Array.Empty<RvcModelInfo>();
            public string? ResolveModelPath(string? value) => value;
            public string? TryResolveModelDisplayName(string? value) => value;
            public string? TryResolveWeightsDirectory() => Path.Combine(root, "weights");
            public string? TryResolveModelIndex(string modelPath) => null;
            public RvcRuntimeInfo ResolveRuntime() => throw new NotSupportedException();
            public IReadOnlyList<string> GetRootCandidates() => new[] { root };
        }
    }
}
