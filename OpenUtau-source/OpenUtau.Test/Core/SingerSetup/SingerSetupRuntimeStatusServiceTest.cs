#nullable enable
using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class SingerSetupRuntimeStatusServiceTest {
        [Fact]
        public async Task GetStatusAsyncReportsReadyRuntimeWhenBackendIsAvailable() {
            var statusService = new SingerSetupRuntimeStatusService(
                runtimeResolver: new StubRuntimeResolver(CreateRuntimeInfo()),
                backendProbe: new StubBackendProbe(new RvcTrainingBackendAvailability {
                    HasCuda = true,
                    CudaDeviceCount = 1,
                }),
                environment: new StubEnvironment(ProductPlatformKind.Windows));

            var status = await statusService.GetStatusAsync();

            Assert.True(status.RuntimeResolved);
            Assert.True(status.TrainingBackendReady);
            Assert.True(status.CanTrainLocally);
            Assert.Contains("local singer setup runtime", status.Notes[0]);
            Assert.Equal("CUDA ready (1 device(s))", status.BackendSummary);
            Assert.Collection(
                status.Components,
                component => {
                    Assert.Equal("Setup files", component.Name);
                    Assert.True(component.IsReady);
                },
                component => {
                    Assert.Equal("Python", component.Name);
                    Assert.True(component.IsReady);
                },
                component => {
                    Assert.Equal("ffmpeg", component.Name);
                    Assert.True(component.IsReady);
                },
                component => {
                    Assert.Equal("Base assets", component.Name);
                    Assert.True(component.IsReady);
                },
                component => {
                    Assert.Equal("Training backend", component.Name);
                    Assert.True(component.IsReady);
                });
        }

        [Fact]
        public async Task GetStatusAsyncReportsMissingTrainingBackendSeparatelyFromRuntime() {
            var statusService = new SingerSetupRuntimeStatusService(
                runtimeResolver: new StubRuntimeResolver(CreateRuntimeInfo()),
                backendProbe: new StubBackendProbe(new RvcTrainingBackendAvailability()),
                environment: new StubEnvironment(ProductPlatformKind.MacOS));

            var status = await statusService.GetStatusAsync();

            Assert.True(status.RuntimeResolved);
            Assert.False(status.TrainingBackendReady);
            Assert.False(status.CanTrainLocally);
            Assert.Contains("does not currently report a usable Metal training backend", status.Summary);
            Assert.Equal("needs attention", status.Components[^1].StateLabel);
            Assert.False(status.Components[^1].IsReady);
        }

        [Fact]
        public async Task GetStatusAsyncReturnsAttentionStateWhenRuntimeCannotBeResolved() {
            var statusService = new SingerSetupRuntimeStatusService(
                runtimeResolver: new ThrowingRuntimeResolver(new DirectoryNotFoundException("Runtime missing")),
                backendProbe: new StubBackendProbe(new RvcTrainingBackendAvailability {
                    HasCuda = true,
                }));

            var status = await statusService.GetStatusAsync();

            Assert.False(status.RuntimeResolved);
            Assert.False(status.TrainingBackendReady);
            Assert.Equal("Singer setup tools need attention", status.Title);
            Assert.Equal("Runtime missing", status.Summary);
            Assert.All(status.Components, component => Assert.False(component.IsReady));
            Assert.Equal("Setup files", status.Components[0].Name);
        }

        static RvcTrainingRuntimeInfo CreateRuntimeInfo() {
            return new RvcTrainingRuntimeInfo {
                VendorSource = "/runtime",
                PythonExePath = "/runtime/python",
                FfmpegPath = "/runtime/ffmpeg",
                ConfigRoot = "/runtime/configs",
                HubertPath = "/runtime/hubert_base.pt",
                RmvpePath = "/runtime/rmvpe.pt",
                WeightRoot = "/runtime/weights",
                LogRoot = "/runtime/logs",
                MuteRoot = "/runtime/logs/mute",
                PreprocessScriptPath = "/runtime/trainset_preprocess_pipeline_print.py",
                ExtractF0ScriptPath = "/runtime/extract_f0_print.py",
                ExtractFeatureScriptPath = "/runtime/extract_feature_print.py",
                TrainScriptPath = "/runtime/train_nsf_sim_cache_sid_load_pretrain.py",
            };
        }

        sealed class StubRuntimeResolver : IRvcTrainingRuntimeResolver {
            readonly RvcTrainingRuntimeInfo runtime;

            public StubRuntimeResolver(RvcTrainingRuntimeInfo runtime) {
                this.runtime = runtime;
            }

            public RvcTrainingRuntimeInfo ResolveRuntime() => runtime;
            public IReadOnlyList<string> GetRootCandidates() => new[] { runtime.VendorSource };
        }

        sealed class ThrowingRuntimeResolver : IRvcTrainingRuntimeResolver {
            readonly Exception exception;

            public ThrowingRuntimeResolver(Exception exception) {
                this.exception = exception;
            }

            public RvcTrainingRuntimeInfo ResolveRuntime() => throw exception;
            public IReadOnlyList<string> GetRootCandidates() => Array.Empty<string>();
        }

        sealed class StubBackendProbe : IRvcTrainingBackendProbe {
            readonly RvcTrainingBackendAvailability availability;

            public StubBackendProbe(RvcTrainingBackendAvailability availability) {
                this.availability = availability;
            }

            public Task<RvcTrainingBackendAvailability> ProbeAsync(
                RvcTrainingRuntimeInfo runtime,
                CancellationToken cancellationToken = default) {
                return Task.FromResult(availability);
            }
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly ProductPlatformKind platform;

            public StubEnvironment(ProductPlatformKind platform) {
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => "/root";
            public string DataPath => "/data";
            public string CachePath => "/cache";
            public string DependencyPath => "/deps";
        }
    }
}
