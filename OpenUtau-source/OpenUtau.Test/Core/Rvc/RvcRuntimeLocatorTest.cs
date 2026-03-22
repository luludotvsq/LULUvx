#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcRuntimeLocatorTest : IDisposable {
        readonly string tempRoot;

        public RvcRuntimeLocatorTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "openutau-rvc-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void ListModelsReadsWeightsFromRuntimeRoot() {
            var weightsDir = Path.Combine(tempRoot, "weights");
            Directory.CreateDirectory(weightsDir);
            File.WriteAllText(Path.Combine(weightsDir, "voice-a.pth"), string.Empty);
            File.WriteAllText(Path.Combine(weightsDir, "voice-b.pth"), string.Empty);
            var resolver = CreateResolver(tempRoot);

            var models = resolver.ListModels();

            Assert.Equal(2, models.Count);
            Assert.Equal("voice-a", models[0].Name);
            Assert.Equal(Path.Combine(weightsDir, "voice-a.pth"), models[0].ModelPath);
            Assert.Equal(Path.Combine(weightsDir, "voice-b.pth"), resolver.ResolveModelPath("voice-b.pth"));
        }

        [Fact]
        public void RenderSettingsCloneDropsDeprecatedTrackRvcModel() {
            var settings = new URenderSettings {
                renderer = "CLASSIC",
                rvcModel = @"D:\RVC\Mangio-RVC-v23.7.0\weights\lufinal.pth",
            };

            var clone = settings.Clone();

            Assert.Equal(settings.renderer, clone.renderer);
            Assert.Null(clone.rvcModel);
        }

        [Fact]
        public void TryResolveModelIndexPrefersIndexBesideCustomModel() {
            var customDir = Path.Combine(tempRoot, "custom-model");
            Directory.CreateDirectory(customDir);
            var modelPath = Path.Combine(customDir, "voice-a.pth");
            var indexPath = Path.Combine(customDir, "voice-a.index");
            File.WriteAllText(modelPath, string.Empty);
            File.WriteAllText(indexPath, string.Empty);
            var resolver = CreateResolver(tempRoot);

            var resolved = resolver.TryResolveModelIndex(modelPath);

            Assert.Equal(indexPath, resolved);
        }

        [Fact]
        public void TryResolveModelIndexFallsBackToRuntimeIndexRoot() {
            var weightsDir = Path.Combine(tempRoot, "weights");
            var indexDir = Path.Combine(tempRoot, "logs", "voice-a");
            Directory.CreateDirectory(weightsDir);
            Directory.CreateDirectory(indexDir);
            var modelPath = Path.Combine(weightsDir, "voice-a.pth");
            var indexPath = Path.Combine(indexDir, "voice-a_v2.index");
            File.WriteAllText(modelPath, string.Empty);
            File.WriteAllText(indexPath, string.Empty);
            var resolver = CreateResolver(tempRoot);

            var resolved = resolver.TryResolveModelIndex(modelPath);

            Assert.Equal(indexPath, resolved);
        }

        [Fact]
        public void ResolveRuntimeSupportsNestedRuntimeLayoutOnMac() {
            var runtimeRoot = Path.Combine(tempRoot, "mac-runtime");
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "runtime", "bin"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "runtime", "assets"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "runtime", "models", "weights"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "runtime", "models", "logs"));
            var pythonPath = Path.Combine(runtimeRoot, "runtime", "bin", "python3");
            var hubertPath = Path.Combine(runtimeRoot, "runtime", "assets", "hubert_base.pt");
            var rmvpePath = Path.Combine(runtimeRoot, "runtime", "assets", "rmvpe.pt");
            File.WriteAllText(pythonPath, string.Empty);
            File.WriteAllText(hubertPath, string.Empty);
            File.WriteAllText(rmvpePath, string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "helper.py"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "batch-helper.py"), string.Empty);
            var resolver = new RvcRuntimeResolver(
                new StubEnvironment(runtimeRoot, ProductPlatformKind.MacOS),
                new StubDependencyPaths(
                    runtimeRoot,
                    Path.Combine(runtimeRoot, "helper.py"),
                    Path.Combine(runtimeRoot, "batch-helper.py"),
                    Path.Combine(runtimeRoot, "scratch")));

            var runtime = resolver.ResolveRuntime();

            Assert.Equal(runtimeRoot, runtime.VendorSource);
            Assert.Equal(pythonPath, runtime.PythonExePath);
            Assert.Equal(hubertPath, runtime.HubertPath);
            Assert.Equal(rmvpePath, runtime.RmvpePath);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "models", "weights"), runtime.WeightRoot);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "models", "logs"), runtime.IndexRoot);
        }

        static RvcRuntimeResolver CreateResolver(string runtimeRoot) {
            var environment = new StubEnvironment(runtimeRoot, ProductPlatformKind.Windows);
            return new RvcRuntimeResolver(
                environment,
                new StubDependencyPaths(
                    runtimeRoot,
                    Path.Combine(runtimeRoot, "helper.py"),
                    Path.Combine(runtimeRoot, "batch-helper.py"),
                    Path.Combine(runtimeRoot, "scratch")));
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly string runtimeRoot;
            readonly ProductPlatformKind platform;

            public StubEnvironment(string runtimeRoot, ProductPlatformKind platform) {
                this.runtimeRoot = runtimeRoot;
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => Path.Combine(runtimeRoot, "Root");
            public string DataPath => Path.Combine(runtimeRoot, "Data");
            public string CachePath => Path.Combine(runtimeRoot, "Cache");
            public string DependencyPath => Path.Combine(runtimeRoot, "Dependencies");
        }

        sealed class StubDependencyPaths : IRvcDependencyPaths {
            readonly string runtimeRoot;

            public StubDependencyPaths(string runtimeRoot, string helperScriptPath, string batchHelperScriptPath, string scratchRoot) {
                this.runtimeRoot = runtimeRoot;
                HelperScriptPath = helperScriptPath;
                BatchHelperScriptPath = batchHelperScriptPath;
                ScratchRoot = scratchRoot;
            }

            public string HelperScriptPath { get; }
            public string BatchHelperScriptPath { get; }
            public string ScratchRoot { get; }

            public IReadOnlyList<string> GetPackagedRuntimeCandidates() {
                return new[] { runtimeRoot };
            }
        }
    }
}
