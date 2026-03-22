#nullable enable
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Platform {
    public class TrainingBackendPolicyTest {
        [Fact]
        public void WindowsPolicyRequiresCuda() {
            var policy = new DefaultTrainingBackendPolicy(new StubEnvironment(ProductPlatformKind.Windows));

            Assert.False(policy.IsSatisfied(new RvcTrainingBackendAvailability { HasMps = true }));
            Assert.True(policy.IsSatisfied(new RvcTrainingBackendAvailability { HasCuda = true, CudaDeviceCount = 1 }));
            Assert.Contains("CUDA", policy.BuildUnavailableSummary());
        }

        [Fact]
        public void MacPolicyRequiresMetal() {
            var policy = new DefaultTrainingBackendPolicy(new StubEnvironment(ProductPlatformKind.MacOS));

            Assert.False(policy.IsSatisfied(new RvcTrainingBackendAvailability { HasCuda = true, CudaDeviceCount = 1 }));
            Assert.True(policy.IsSatisfied(new RvcTrainingBackendAvailability { HasMps = true }));
            Assert.Contains("Metal", policy.BuildUnavailableSummary());
        }

        [Fact]
        public void LinuxPolicyUsesMachineWording() {
            var policy = new DefaultTrainingBackendPolicy(new StubEnvironment(ProductPlatformKind.Linux));

            Assert.Contains("machine", policy.BuildUnavailableSummary());
            Assert.Contains("machine", policy.BuildExpectationNote());
        }

        sealed class StubEnvironment : IProductEnvironment {
            public StubEnvironment(ProductPlatformKind platform) {
                Platform = platform;
            }

            public ProductPlatformKind Platform { get; }
            public string RootPath => "/root";
            public string DataPath => "/data";
            public string CachePath => "/cache";
            public string DependencyPath => "/deps";
        }
    }
}
