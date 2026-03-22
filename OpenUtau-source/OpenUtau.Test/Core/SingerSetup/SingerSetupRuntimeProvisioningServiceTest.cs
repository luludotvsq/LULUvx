#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class SingerSetupRuntimeProvisioningServiceTest : IDisposable {
        readonly string tempRoot;

        public SingerSetupRuntimeProvisioningServiceTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-runtime-provisioning-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void GetStatusReportsProvisionablePackagedRuntime() {
            var environment = new StubEnvironment(tempRoot);
            var bundledRuntimeRoot = Path.Combine(environment.RootPath, "Dependencies", "Rvc");
            CreateRuntimeRoot(bundledRuntimeRoot);

            var service = new SingerSetupRuntimeProvisioningService(
                environment: environment,
                dependencyPaths: new StubDependencyPaths(bundledRuntimeRoot));

            var status = service.GetStatus();

            Assert.False(status.RuntimeInstalled);
            Assert.True(status.CanProvisionFromBundle);
            Assert.Equal(NormalizePath(Path.Combine(environment.DependencyPath, "Rvc")), NormalizePath(status.TargetRuntimeRoot));
            Assert.Equal(NormalizePath(bundledRuntimeRoot), NormalizePath(status.BundledRuntimeRoot));
        }

        [Fact]
        public void EnsureRuntimeAvailableCopiesBundledRuntimeToDependencyRoot() {
            var environment = new StubEnvironment(tempRoot);
            var bundledRuntimeRoot = Path.Combine(environment.RootPath, "Dependencies", "Rvc");
            var targetRuntimeRoot = Path.Combine(environment.DependencyPath, "Rvc");
            CreateRuntimeRoot(bundledRuntimeRoot);

            var service = new SingerSetupRuntimeProvisioningService(
                environment: environment,
                dependencyPaths: new StubDependencyPaths(bundledRuntimeRoot));

            var status = service.EnsureRuntimeAvailable();

            Assert.True(status.RuntimeInstalled);
            Assert.True(Directory.Exists(targetRuntimeRoot));
            Assert.True(File.Exists(Path.Combine(targetRuntimeRoot, "run-rvc-infer.py")));
            Assert.True(File.Exists(Path.Combine(targetRuntimeRoot, "run-rvc-batch-infer.py")));
            Assert.True(File.Exists(Path.Combine(targetRuntimeRoot, "configs", "40k.json")));
            Assert.True(File.Exists(Path.Combine(targetRuntimeRoot, "i18n", "en_US.json")));
            Assert.True(File.Exists(Path.Combine(targetRuntimeRoot, "logs", "mute", "0_gt_wavs", "mute40k.wav")));
            Assert.True(Directory.Exists(Path.Combine(targetRuntimeRoot, "weights")));
            var myUtilsText = File.ReadAllText(Path.Combine(targetRuntimeRoot, "my_utils.py"));
            Assert.DoesNotContain("TEMP/db:cachedb", myUtilsText);
            Assert.Contains("conn = None", myUtilsText);
            var featureScriptText = File.ReadAllText(Path.Combine(targetRuntimeRoot, "extract_feature_print.py"));
            Assert.DoesNotContain("model = model.half()", featureScriptText);
            Assert.Contains("model = model.float()", featureScriptText);
            var trainScriptText = File.ReadAllText(Path.Combine(targetRuntimeRoot, "train_nsf_sim_cache_sid_load_pretrain.py"));
            Assert.DoesNotContain("TEMP/db:cachedb", trainScriptText);
            Assert.Contains("CREATE TABLE IF NOT EXISTS stop_train", trainScriptText);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        static void CreateRuntimeRoot(string root) {
            Directory.CreateDirectory(Path.Combine(root, "configs"));
            Directory.CreateDirectory(Path.Combine(root, "i18n"));
            Directory.CreateDirectory(Path.Combine(root, "logs", "mute", "0_gt_wavs"));
            File.WriteAllText(Path.Combine(root, "run-rvc-infer.py"), "# helper");
            File.WriteAllText(Path.Combine(root, "run-rvc-batch-infer.py"), "# batch helper");
            File.WriteAllText(Path.Combine(root, "my_utils.py"), string.Join("\r\n", new[] {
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
            File.WriteAllText(Path.Combine(root, "train_nsf_sim_cache_sid_load_pretrain.py"), string.Join("\r\n", new[] {
                "def train():",
                "    conn = sqlite3.connect('TEMP/db:cachedb?mode=memory&cache=shared', check_same_thread=False)",
                "    cursor = conn.cursor()",
            }));
            File.WriteAllText(Path.Combine(root, "extract_feature_print.py"), string.Join("\r\n", new[] {
                "model = models[0]",
                "model = model.to(device)",
                "if device not in [\"mps\", \"cpu\"]:",
                "    model = model.half()",
                "inputs = {",
                "    \"source\": feats.half().to(device)",
                "    if device not in [\"mps\", \"cpu\"]",
                "    else feats.to(device),",
                "}",
            }));
            File.WriteAllText(Path.Combine(root, "configs", "40k.json"), "{}");
            File.WriteAllText(Path.Combine(root, "i18n", "en_US.json"), "{}");
            File.WriteAllText(Path.Combine(root, "logs", "mute", "0_gt_wavs", "mute40k.wav"), string.Empty);
        }

        static string NormalizePath(string path) {
            return path.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly string root;

            public StubEnvironment(string root) {
                this.root = root;
            }

            public ProductPlatformKind Platform => ProductPlatformKind.Windows;
            public string RootPath => Path.Combine(root, "Root");
            public string DataPath => Path.Combine(root, "Data");
            public string CachePath => Path.Combine(root, "Cache");
            public string DependencyPath => Path.Combine(DataPath, "Dependencies");
        }

        sealed class StubDependencyPaths : IRvcDependencyPaths {
            readonly IReadOnlyList<string> runtimeCandidates;

            public StubDependencyPaths(params string[] runtimeCandidates) {
                this.runtimeCandidates = runtimeCandidates;
            }

            public string HelperScriptPath => string.Empty;
            public string BatchHelperScriptPath => string.Empty;
            public string ScratchRoot => string.Empty;

            public IReadOnlyList<string> GetPackagedRuntimeCandidates() => runtimeCandidates;
        }
    }
}
