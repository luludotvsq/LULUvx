#nullable enable
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcRuntimeLayoutTest {
        [Fact]
        public void WindowsPythonCandidatesMatchBundledRuntimeLayout() {
            var runtimeRoot = @"C:\runtime";
            var layout = new RvcRuntimeLayout(new StubEnvironment(ProductPlatformKind.Windows));

            var candidates = layout.GetPythonCandidates(runtimeRoot);

            Assert.Equal(4, candidates.Count);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "python.exe"), candidates[0]);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "bin", "python.exe"), candidates[1]);
            Assert.Equal(Path.Combine(runtimeRoot, "python", "python.exe"), candidates[2]);
            Assert.Equal(Path.Combine(runtimeRoot, "venv", "Scripts", "python.exe"), candidates[3]);
        }

        [Fact]
        public void MacPythonCandidatesIncludeDirectRuntimePythonBinary() {
            var runtimeRoot = "/runtime";
            var layout = new RvcRuntimeLayout(new StubEnvironment(ProductPlatformKind.MacOS));

            var candidates = layout.GetPythonCandidates(runtimeRoot);

            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "python"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "bin", "python"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "bin", "python3"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "python", "bin", "python"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "python", "bin", "python3"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "venv", "bin", "python"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "venv", "bin", "python3"), candidates);
        }

        [Fact]
        public void SharedLayoutReturnsExpectedConfigAndScriptCandidates() {
            var runtimeRoot = "/runtime";
            var layout = new RvcRuntimeLayout(new StubEnvironment(ProductPlatformKind.MacOS));

            var configCandidates = layout.GetConfigRootCandidates(runtimeRoot);
            var scriptCandidates = layout.GetScriptCandidates(runtimeRoot, "train.py");

            Assert.Equal(2, configCandidates.Count);
            Assert.Equal(Path.Combine(runtimeRoot, "configs"), configCandidates[0]);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "configs"), configCandidates[1]);
            Assert.Equal(6, scriptCandidates.Count);
            Assert.Equal(Path.Combine(runtimeRoot, "train.py"), scriptCandidates[0]);
            Assert.Equal(Path.Combine(runtimeRoot, "tools", "train.py"), scriptCandidates[1]);
            Assert.Equal(Path.Combine(runtimeRoot, "train", "train.py"), scriptCandidates[2]);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "train.py"), scriptCandidates[3]);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "tools", "train.py"), scriptCandidates[4]);
            Assert.Equal(Path.Combine(runtimeRoot, "runtime", "train", "train.py"), scriptCandidates[5]);
        }

        [Fact]
        public void SharedLayoutIncludesNestedRuntimeAssetsAndLogs() {
            var runtimeRoot = "/runtime";
            var layout = new RvcRuntimeLayout(new StubEnvironment(ProductPlatformKind.MacOS));

            var hubertCandidates = layout.GetHubertCandidates(runtimeRoot);
            var weightCandidates = layout.GetWeightRootCandidates(runtimeRoot);
            var logCandidates = layout.GetLogRootCandidates(runtimeRoot);
            var muteCandidates = layout.GetMuteRootCandidates(runtimeRoot);

            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "assets", "hubert_base.pt"), hubertCandidates);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "models", "weights"), weightCandidates);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "models", "logs"), logCandidates);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "models", "logs", "mute"), muteCandidates);
        }

        [Fact]
        public void SharedLayoutProvidesPlatformSpecificFfmpegCandidates() {
            var runtimeRoot = "/runtime";
            var layout = new RvcRuntimeLayout(new StubEnvironment(ProductPlatformKind.MacOS));

            var candidates = layout.GetFfmpegCandidates(runtimeRoot);

            Assert.Equal(Path.Combine(runtimeRoot, "ffmpeg"), candidates[0]);
            Assert.Contains(Path.Combine(runtimeRoot, "runtime", "bin", "ffmpeg"), candidates);
            Assert.Contains(Path.Combine(runtimeRoot, "ffmpeg", "bin", "ffmpeg"), candidates);
        }

        sealed class StubEnvironment : IProductEnvironment {
            public StubEnvironment(ProductPlatformKind platform) {
                Platform = platform;
            }

            public ProductPlatformKind Platform { get; }
            public string RootPath => Platform == ProductPlatformKind.Windows ? @"C:\LULUvx" : "/Applications/LULUvx";
            public string DataPath => Path.Combine(RootPath, "Data");
            public string CachePath => Path.Combine(RootPath, "Cache");
            public string DependencyPath => Path.Combine(RootPath, "Dependencies");
        }
    }
}
