#nullable enable
using System;
using System.IO;
using OpenUtau.Core.Platform;
using Xunit;

namespace OpenUtau.Test.Core.Platform {
    public class FfmpegLocatorTest : IDisposable {
        readonly string tempRoot;
        readonly string? oldFfmpegEnv;
        readonly string? oldRvcRootEnv;

        public FfmpegLocatorTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-ffmpeg-locator-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            oldFfmpegEnv = Environment.GetEnvironmentVariable("LULUVX_FFMPEG");
            oldRvcRootEnv = Environment.GetEnvironmentVariable("LULUVX_RVC_ROOT");
        }

        [Fact]
        public void TryResolvePrefersEnvironmentOverride() {
            var ffmpegPath = Path.Combine(tempRoot, "env-ffmpeg.exe");
            File.WriteAllText(ffmpegPath, string.Empty);
            Environment.SetEnvironmentVariable("LULUVX_FFMPEG", ffmpegPath);
            Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", null);

            var locator = new FfmpegLocator(
                new StubEnvironment(tempRoot, ProductPlatformKind.Windows),
                whereIs: _ => null);

            Assert.Equal(ffmpegPath, locator.TryResolve());
        }

        [Fact]
        public void TryResolveUsesPackagedDependencyCandidateWhenPresent() {
            Environment.SetEnvironmentVariable("LULUVX_FFMPEG", null);
            Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", null);
            var dependencyRoot = Path.Combine(tempRoot, "Dependencies", "Ffmpeg");
            Directory.CreateDirectory(dependencyRoot);
            var ffmpegPath = Path.Combine(dependencyRoot, "ffmpeg.exe");
            File.WriteAllText(ffmpegPath, string.Empty);

            var locator = new FfmpegLocator(
                new StubEnvironment(tempRoot, ProductPlatformKind.Windows),
                whereIs: _ => null);

            Assert.Equal(ffmpegPath, locator.TryResolve());
        }

        [Fact]
        public void TryResolveUsesPackagedRuntimeCandidateWhenPresent() {
            Environment.SetEnvironmentVariable("LULUVX_FFMPEG", null);
            Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", null);
            var runtimeRoot = Path.Combine(tempRoot, "Dependencies", "Rvc");
            var runtimeBin = Path.Combine(runtimeRoot, "runtime", "bin");
            Directory.CreateDirectory(runtimeBin);
            var ffmpegPath = Path.Combine(runtimeBin, "ffmpeg");
            File.WriteAllText(ffmpegPath, string.Empty);

            var locator = new FfmpegLocator(
                new StubEnvironment(tempRoot, ProductPlatformKind.MacOS),
                whereIs: _ => null);

            Assert.Equal(ffmpegPath, locator.TryResolve());
        }

        public void Dispose() {
            Environment.SetEnvironmentVariable("LULUVX_FFMPEG", oldFfmpegEnv);
            Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", oldRvcRootEnv);
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly string root;
            readonly ProductPlatformKind platform;

            public StubEnvironment(string root, ProductPlatformKind platform) {
                this.root = root;
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => Path.Combine(root, "Root");
            public string DataPath => Path.Combine(root, "Data");
            public string CachePath => Path.Combine(root, "Cache");
            public string DependencyPath => Path.Combine(root, "Dependencies");
        }
    }
}
