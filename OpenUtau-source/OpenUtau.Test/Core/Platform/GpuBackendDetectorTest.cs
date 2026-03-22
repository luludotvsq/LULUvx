#nullable enable
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;
using Xunit;

namespace OpenUtau.Test.Core.Platform {
    public class GpuBackendDetectorTest {
        [Fact]
        public void GetBackendsReturnsWindowsChoices() {
            var detector = new DefaultGpuBackendDetector(
                new StubEnvironment(ProductPlatformKind.Windows));

            var names = detector.GetBackends().Select(info => info.DisplayName).ToArray();

            Assert.Equal(new[] { "CPU", "DirectML", "CUDA" }, names);
        }

        [Fact]
        public void GetBackendsReturnsMacChoices() {
            var detector = new DefaultGpuBackendDetector(
                new StubEnvironment(ProductPlatformKind.MacOS));

            var names = detector.GetBackends().Select(info => info.DisplayName).ToArray();

            Assert.Equal(new[] { "CPU", "Metal" }, names);
        }

        [Fact]
        public void GetBackendsReturnsLinuxChoices() {
            var detector = new DefaultGpuBackendDetector(
                new StubEnvironment(ProductPlatformKind.Linux));

            var names = detector.GetBackends().Select(info => info.DisplayName).ToArray();

            Assert.Equal(new[] { "CPU", "CUDA" }, names);
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly ProductPlatformKind platform;

            public StubEnvironment(ProductPlatformKind platform) {
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => Path.Combine("root");
            public string DataPath => Path.Combine("data");
            public string CachePath => Path.Combine("cache");
            public string DependencyPath => Path.Combine("deps");
        }
    }
}
