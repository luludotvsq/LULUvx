using System;
using System.Collections.Generic;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.Platform {
    public sealed class TrainingBackendRequirement {
        public IReadOnlyList<GpuBackendKind> PreferredBackends { get; init; } = Array.Empty<GpuBackendKind>();
        public string UnavailableSummary { get; init; } = string.Empty;
        public string ExpectationNote { get; init; } = string.Empty;
    }

    public interface ITrainingBackendPolicy {
        TrainingBackendRequirement GetRequirement();
        bool IsSatisfied(RvcTrainingBackendAvailability availability);
        string BuildUnavailableSummary();
        string BuildExpectationNote();
    }

    public sealed class DefaultTrainingBackendPolicy : ITrainingBackendPolicy {
        readonly IProductEnvironment environment;

        public DefaultTrainingBackendPolicy(IProductEnvironment? environment = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
        }

        public TrainingBackendRequirement GetRequirement() {
            return environment.Platform switch {
                ProductPlatformKind.MacOS => new TrainingBackendRequirement {
                    PreferredBackends = new[] { GpuBackendKind.Metal },
                    UnavailableSummary =
                        "LULUvx found the local runtime, but this Mac does not currently report a usable Metal training backend.",
                    ExpectationNote = "This Mac needs Apple Metal support for local voice training.",
                },
                ProductPlatformKind.Windows => new TrainingBackendRequirement {
                    PreferredBackends = new[] { GpuBackendKind.Cuda },
                    UnavailableSummary =
                        "LULUvx found the local runtime, but this PC does not currently report a usable CUDA training backend.",
                    ExpectationNote = "This PC needs a CUDA-capable GPU for local voice training.",
                },
                ProductPlatformKind.Linux => new TrainingBackendRequirement {
                    PreferredBackends = new[] { GpuBackendKind.Cuda },
                    UnavailableSummary =
                        "LULUvx found the local runtime, but this machine does not currently report a usable CUDA training backend.",
                    ExpectationNote = "This machine needs a CUDA-capable GPU for local voice training.",
                },
                _ => new TrainingBackendRequirement {
                    PreferredBackends = Array.Empty<GpuBackendKind>(),
                    UnavailableSummary =
                        "LULUvx found the local runtime, but it could not verify a supported local training backend.",
                    ExpectationNote = "LULUvx could not determine a supported local voice training backend for this platform.",
                },
            };
        }

        public bool IsSatisfied(RvcTrainingBackendAvailability availability) {
            var requirement = GetRequirement();
            foreach (var backend in requirement.PreferredBackends) {
                if (HasBackend(availability, backend)) {
                    return true;
                }
            }
            return requirement.PreferredBackends.Count == 0 && availability.CanTrain;
        }

        public string BuildUnavailableSummary() {
            return GetRequirement().UnavailableSummary;
        }

        public string BuildExpectationNote() {
            return GetRequirement().ExpectationNote;
        }

        static bool HasBackend(RvcTrainingBackendAvailability availability, GpuBackendKind backend) {
            return backend switch {
                GpuBackendKind.Cuda => availability.HasCuda,
                GpuBackendKind.Metal => availability.HasMps,
                _ => false,
            };
        }
    }
}
