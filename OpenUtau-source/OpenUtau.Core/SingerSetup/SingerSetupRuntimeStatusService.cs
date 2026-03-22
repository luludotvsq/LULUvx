using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupRuntimeComponentStatus {
        public string Name { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public bool IsReady { get; init; }
        public string StateLabel => IsReady ? "ready" : "needs attention";
    }

    public sealed class SingerSetupRuntimeStatus {
        public bool RuntimeResolved { get; init; }
        public bool TrainingBackendReady { get; init; }
        public bool CanTrainLocally => RuntimeResolved && TrainingBackendReady;
        public bool CanInstallPackagedRuntime { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Summary { get; init; } = string.Empty;
        public string RuntimeRoot { get; init; } = string.Empty;
        public string RuntimeInstallSummary { get; init; } = string.Empty;
        public string BackendSummary { get; init; } = string.Empty;
        public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
        public IReadOnlyList<SingerSetupRuntimeComponentStatus> Components { get; init; } =
            Array.Empty<SingerSetupRuntimeComponentStatus>();
    }

    public interface ISingerSetupRuntimeStatusService {
        Task<SingerSetupRuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    }

    public sealed class SingerSetupRuntimeStatusService : ISingerSetupRuntimeStatusService {
        readonly IRvcTrainingRuntimeResolver runtimeResolver;
        readonly IRvcTrainingBackendProbe backendProbe;
        readonly IProductEnvironment environment;
        readonly ITrainingBackendPolicy trainingBackendPolicy;
        readonly ISingerSetupRuntimeProvisioningService runtimeProvisioningService;

        public SingerSetupRuntimeStatusService(
            IRvcTrainingRuntimeResolver? runtimeResolver = null,
            IRvcTrainingBackendProbe? backendProbe = null,
            IProductEnvironment? environment = null,
            ITrainingBackendPolicy? trainingBackendPolicy = null,
            ISingerSetupRuntimeProvisioningService? runtimeProvisioningService = null) {
            this.runtimeResolver = runtimeResolver ?? new RvcTrainingRuntimeResolver();
            this.backendProbe = backendProbe ?? new RvcTrainingBackendProbe();
            this.environment = environment ?? new DefaultProductEnvironment();
            this.trainingBackendPolicy = trainingBackendPolicy ?? new DefaultTrainingBackendPolicy(this.environment);
            this.runtimeProvisioningService = runtimeProvisioningService ?? new SingerSetupRuntimeProvisioningService(this.environment);
        }

        public async Task<SingerSetupRuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default) {
            var runtimeProvisioning = runtimeProvisioningService.GetStatus();
            try {
                var runtime = runtimeResolver.ResolveRuntime();
                var availability = await backendProbe.ProbeAsync(runtime, cancellationToken);
                var notes = BuildRuntimeNotes(runtime, availability);
                if (!trainingBackendPolicy.IsSatisfied(availability)) {
                    return new SingerSetupRuntimeStatus {
                        RuntimeResolved = true,
                        TrainingBackendReady = false,
                        CanInstallPackagedRuntime = false,
                        Title = "Singer setup tools are ready, but training is not",
                        Summary = trainingBackendPolicy.BuildUnavailableSummary(),
                        RuntimeRoot = runtime.VendorSource,
                        RuntimeInstallSummary = runtimeProvisioning.Summary,
                        BackendSummary = availability.Summary,
                        Notes = notes,
                        Components = BuildComponents(runtime, availability, runtimeReady: true),
                    };
                }
                return new SingerSetupRuntimeStatus {
                    RuntimeResolved = true,
                    TrainingBackendReady = true,
                    CanInstallPackagedRuntime = false,
                    Title = "Singer setup tools are ready",
                    Summary = "LULUvx can train and build a personal singer on this computer.",
                    RuntimeRoot = runtime.VendorSource,
                    RuntimeInstallSummary = runtimeProvisioning.Summary,
                    BackendSummary = availability.Summary,
                    Notes = notes,
                    Components = BuildComponents(runtime, availability, runtimeReady: true),
                };
            } catch (Exception ex) {
                if (runtimeProvisioning.CanProvisionFromBundle) {
                    return new SingerSetupRuntimeStatus {
                        RuntimeResolved = false,
                        TrainingBackendReady = false,
                        CanInstallPackagedRuntime = true,
                        Title = "Singer setup tools are ready to install",
                        Summary = runtimeProvisioning.Summary,
                        RuntimeRoot = runtimeProvisioning.TargetRuntimeRoot,
                        RuntimeInstallSummary = runtimeProvisioning.Summary,
                        BackendSummary = "Not installed",
                        Notes = new[] {
                            "LULUvx found packaged singer setup tools and can prepare them for this user profile.",
                            "Once the setup files are prepared, LULUvx will recheck the local training backend."
                        },
                        Components = BuildProvisionableComponents(runtimeProvisioning),
                    };
                }
                return new SingerSetupRuntimeStatus {
                    RuntimeResolved = false,
                    TrainingBackendReady = false,
                    CanInstallPackagedRuntime = false,
                    Title = "Singer setup tools need attention",
                    Summary = ex.Message,
                    RuntimeInstallSummary = runtimeProvisioning.Summary,
                    BackendSummary = "Unavailable",
                    Notes = Array.Empty<string>(),
                    Components = BuildUnavailableComponents(ex.Message),
                };
            }
        }

        IReadOnlyList<SingerSetupRuntimeComponentStatus> BuildComponents(
            RvcTrainingRuntimeInfo runtime,
            RvcTrainingBackendAvailability availability,
            bool runtimeReady) {
            return new[] {
                new SingerSetupRuntimeComponentStatus {
                    Name = "Setup files",
                    Detail = runtimeReady
                        ? "Bundled singer setup files were found."
                        : "Bundled singer setup files still need attention.",
                    IsReady = runtimeReady,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Python",
                    Detail = string.IsNullOrWhiteSpace(runtime.PythonExePath)
                        ? "Python could not be located."
                        : $"Ready at {runtime.PythonExePath}",
                    IsReady = !string.IsNullOrWhiteSpace(runtime.PythonExePath),
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "ffmpeg",
                    Detail = string.IsNullOrWhiteSpace(runtime.FfmpegPath)
                        ? "ffmpeg could not be located."
                        : $"Ready at {runtime.FfmpegPath}",
                    IsReady = !string.IsNullOrWhiteSpace(runtime.FfmpegPath),
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Base assets",
                    Detail = HasBaseAssets(runtime)
                        ? "The required setup assets are available."
                        : "Some required setup assets are still missing.",
                    IsReady = HasBaseAssets(runtime),
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Training backend",
                    Detail = trainingBackendPolicy.IsSatisfied(availability)
                        ? availability.Summary
                        : trainingBackendPolicy.BuildUnavailableSummary(),
                    IsReady = trainingBackendPolicy.IsSatisfied(availability),
                },
            };
        }

        IReadOnlyList<SingerSetupRuntimeComponentStatus> BuildUnavailableComponents(string message) {
            return new[] {
                new SingerSetupRuntimeComponentStatus {
                    Name = "Setup files",
                    Detail = message,
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Python",
                    Detail = "LULUvx checks this after the setup files are available.",
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "ffmpeg",
                    Detail = "LULUvx checks this after the setup files are available.",
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Base assets",
                    Detail = "LULUvx checks this after the setup files are available.",
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Training backend",
                    Detail = "LULUvx checks this after the setup files are available.",
                    IsReady = false,
                },
            };
        }

        IReadOnlyList<SingerSetupRuntimeComponentStatus> BuildProvisionableComponents(
            SingerSetupRuntimeProvisioningStatus runtimeProvisioning) {
            return new[] {
                new SingerSetupRuntimeComponentStatus {
                    Name = "Setup files",
                    Detail = runtimeProvisioning.Summary,
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Packaged tools",
                    Detail = $"Bundled setup tools were found at {runtimeProvisioning.BundledRuntimeRoot}.",
                    IsReady = true,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Install target",
                    Detail = $"LULUvx will prepare the local runtime at {runtimeProvisioning.TargetRuntimeRoot}.",
                    IsReady = false,
                },
                new SingerSetupRuntimeComponentStatus {
                    Name = "Training backend",
                    Detail = "LULUvx will check the local training backend after the packaged setup files are prepared.",
                    IsReady = false,
                },
            };
        }

        IReadOnlyList<string> BuildRuntimeNotes(
            RvcTrainingRuntimeInfo runtime,
            RvcTrainingBackendAvailability availability) {
            var notes = new List<string> {
                "LULUvx found the local singer setup runtime on this computer.",
                $"Training backend: {availability.Summary}",
                "Audio conversion tools are available for singer setup.",
            };
            notes.Add(trainingBackendPolicy.BuildExpectationNote());
            return notes;
        }

        static bool HasBaseAssets(RvcTrainingRuntimeInfo runtime) {
            return !string.IsNullOrWhiteSpace(runtime.ConfigRoot)
                && !string.IsNullOrWhiteSpace(runtime.HubertPath)
                && !string.IsNullOrWhiteSpace(runtime.RmvpePath)
                && !string.IsNullOrWhiteSpace(runtime.MuteRoot);
        }
    }
}
