#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcDependencyPathsTest : IDisposable {
        readonly string tempRoot;
        readonly string? oldRoot;

        public RvcDependencyPathsTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-rvc-paths-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            oldRoot = Environment.GetEnvironmentVariable("LULUVX_RVC_ROOT");
        }

        [Fact]
        public void GetRootCandidatesIncludesPackagedRuntimeCandidates() {
            var environment = new StubEnvironment(tempRoot, ProductPlatformKind.Windows);
            var dependencyPaths = new RvcDependencyPaths(environment);
            var resolver = new RvcRuntimeResolver(environment, dependencyPaths);

            var candidates = resolver.GetRootCandidates();

            Assert.Contains(Path.Combine(tempRoot, "Dependencies", "Rvc"), candidates);
            Assert.Contains(Path.Combine(tempRoot, "Root", "Dependencies", "Rvc"), candidates);
            Assert.Contains(Path.Combine(tempRoot, "Root", "Tools", "RvcRuntime"), candidates);
        }

        [Fact]
        public void ResolveRuntimeUsesDependencyPathsForHelperAndScratchRoots() {
            var runtimeRoot = Path.Combine(tempRoot, "Runtime");
            Directory.CreateDirectory(runtimeRoot);
            File.WriteAllText(Path.Combine(runtimeRoot, "hubert_base.pt"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeRoot, "rmvpe.pt"), string.Empty);
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "weights"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "logs"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "runtime"));
            File.WriteAllText(Path.Combine(runtimeRoot, "runtime", "python.exe"), string.Empty);
            var helperScript = Path.Combine(tempRoot, "CustomTools", "Rvc", "run-rvc-infer.py");
            var batchHelperScript = Path.Combine(tempRoot, "CustomTools", "Rvc", "run-rvc-batch-infer.py");
            Directory.CreateDirectory(Path.GetDirectoryName(helperScript)!);
            File.WriteAllText(helperScript, "# helper");
            File.WriteAllText(batchHelperScript, "# batch-helper");
            var scratchRoot = Path.Combine(tempRoot, "Scratch", "Rvc");
            var resolver = new RvcRuntimeResolver(
                new StubEnvironment(tempRoot, ProductPlatformKind.Windows),
                new StubDependencyPaths(runtimeRoot, helperScript, batchHelperScript, scratchRoot));

            var runtime = resolver.ResolveRuntime();

            Assert.Equal(helperScript, runtime.HelperScriptPath);
            Assert.Equal(batchHelperScript, runtime.BatchHelperScriptPath);
            Assert.Equal(scratchRoot, runtime.ScratchRoot);
            Assert.True(Directory.Exists(scratchRoot));
        }

        [Fact]
        public void GetPackagedRuntimeCandidatesIncludesMacBundleResourceLocations() {
            var environment = new StubEnvironment(tempRoot, ProductPlatformKind.MacOS);
            var dependencyPaths = new RvcDependencyPaths(environment);

            var candidates = dependencyPaths.GetPackagedRuntimeCandidates();

            Assert.Contains(Path.Combine(tempRoot, "Dependencies", "Rvc"), candidates);
            Assert.Contains(Path.Combine(tempRoot, "Root", "Dependencies", "Rvc"), candidates);
            Assert.Contains(Path.Combine(tempRoot, "Root", "Tools", "RvcRuntime"), candidates);
            Assert.Contains(Path.GetFullPath(Path.Combine(tempRoot, "Root", "..", "Resources", "Dependencies", "Rvc")), candidates);
            Assert.Contains(Path.GetFullPath(Path.Combine(tempRoot, "Root", "..", "Resources", "Tools", "RvcRuntime")), candidates);
        }

        [Fact]
        public void HelperScriptPathUsesMacBundleResourceCandidateWhenPresent() {
            var environment = new StubEnvironment(tempRoot, ProductPlatformKind.MacOS);
            var helperScript = Path.GetFullPath(Path.Combine(tempRoot, "Root", "..", "Resources", "Tools", "Rvc", "run-rvc-infer.py"));
            Directory.CreateDirectory(Path.GetDirectoryName(helperScript)!);
            File.WriteAllText(helperScript, "# helper");
            var dependencyPaths = new RvcDependencyPaths(environment);

            Assert.Equal(helperScript, dependencyPaths.HelperScriptPath);
        }

        public void Dispose() {
            Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", oldRoot);
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly string baseRoot;
            readonly ProductPlatformKind platform;

            public StubEnvironment(string baseRoot, ProductPlatformKind platform) {
                this.baseRoot = baseRoot;
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => Path.Combine(baseRoot, "Root");
            public string DataPath => Path.Combine(baseRoot, "Data");
            public string CachePath => Path.Combine(baseRoot, "Cache");
            public string DependencyPath => Path.Combine(baseRoot, "Dependencies");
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
