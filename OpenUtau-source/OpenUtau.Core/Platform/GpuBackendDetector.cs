using System.Collections.Generic;

namespace OpenUtau.Core.Platform {
    public enum GpuBackendKind {
        Cpu,
        DirectML,
        Cuda,
        Metal,
    }

    public sealed class GpuBackendInfo {
        public GpuBackendKind Kind { get; init; }
        public string DisplayName { get; init; } = string.Empty;
        public bool IsSupportedOnPlatform { get; init; }
    }

    public interface IGpuBackendDetector {
        IReadOnlyList<GpuBackendInfo> GetBackends();
    }

    public sealed class DefaultGpuBackendDetector : IGpuBackendDetector {
        readonly IProductEnvironment environment;

        public DefaultGpuBackendDetector(IProductEnvironment? environment = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
        }

        public IReadOnlyList<GpuBackendInfo> GetBackends() {
            var backends = new List<GpuBackendInfo> {
                new GpuBackendInfo {
                    Kind = GpuBackendKind.Cpu,
                    DisplayName = "CPU",
                    IsSupportedOnPlatform = true,
                },
            };
            switch (environment.Platform) {
                case ProductPlatformKind.Windows:
                    backends.Add(new GpuBackendInfo {
                        Kind = GpuBackendKind.DirectML,
                        DisplayName = "DirectML",
                        IsSupportedOnPlatform = true,
                    });
                    backends.Add(new GpuBackendInfo {
                        Kind = GpuBackendKind.Cuda,
                        DisplayName = "CUDA",
                        IsSupportedOnPlatform = true,
                    });
                    break;
                case ProductPlatformKind.MacOS:
                    backends.Add(new GpuBackendInfo {
                        Kind = GpuBackendKind.Metal,
                        DisplayName = "Metal",
                        IsSupportedOnPlatform = true,
                    });
                    break;
                case ProductPlatformKind.Linux:
                    backends.Add(new GpuBackendInfo {
                        Kind = GpuBackendKind.Cuda,
                        DisplayName = "CUDA",
                        IsSupportedOnPlatform = true,
                    });
                    break;
            }
            return backends;
        }
    }
}
