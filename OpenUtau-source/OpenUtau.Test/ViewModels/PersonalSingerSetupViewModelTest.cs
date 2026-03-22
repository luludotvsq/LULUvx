#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.Platform;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.ViewModels {
    public class PersonalSingerSetupViewModelTest {
        [Fact]
        public void OpenRuntimeFolderUsesInjectedOpener() {
            using var temp = new TempDirectory();
            var opener = new StubExternalResourceOpener();
            var viewModel = CreateViewModel(opener);
            var runtimePath = Path.Combine(temp.Path, "Runtime");

            viewModel.RuntimeFolderPath = runtimePath;
            viewModel.OpenRuntimeFolder();

            Assert.True(Directory.Exists(runtimePath));
            Assert.Equal(runtimePath, opener.LastOpenedFolder);
        }

        [Fact]
        public void OpenInstalledSingerFolderUsesInjectedOpener() {
            using var temp = new TempDirectory();
            var opener = new StubExternalResourceOpener();
            var viewModel = CreateViewModel(opener);
            var singerPath = Path.Combine(temp.Path, "Singer");
            Directory.CreateDirectory(singerPath);

            viewModel.InstalledSingerPath = singerPath;
            viewModel.OpenInstalledSingerFolder();

            Assert.Equal(singerPath, opener.LastOpenedFolder);
        }

        static PersonalSingerSetupViewModel CreateViewModel(StubExternalResourceOpener opener) {
            return new PersonalSingerSetupViewModel(
                runtimeStatusService: new StubRuntimeStatusService(),
                runtimeSupportService: new StubRuntimeSupportService(),
                externalResourceOpener: opener);
        }

        sealed class StubExternalResourceOpener : IExternalResourceOpener {
            public string? LastOpenedFolder { get; private set; }

            public void OpenFolder(string path) {
                LastOpenedFolder = path;
            }

            public void RevealFile(string path) {
            }

            public void OpenWeb(string url) {
            }
        }

        sealed class StubRuntimeStatusService : ISingerSetupRuntimeStatusService {
            public Task<SingerSetupRuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default) {
                return Task.FromResult(new SingerSetupRuntimeStatus {
                    RuntimeResolved = true,
                    TrainingBackendReady = true,
                    Title = "Singer setup tools are ready",
                    Summary = "Test status",
                    Notes = Array.Empty<string>(),
                    Components = Array.Empty<SingerSetupRuntimeComponentStatus>(),
                });
            }
        }

        sealed class StubRuntimeSupportService : ISingerSetupRuntimeSupportService {
            public SingerSetupRuntimePaths GetPaths() {
                return new SingerSetupRuntimePaths {
                    DependencyRoot = "/dependencies",
                    PreferredRuntimeRoot = "/runtime",
                    HelperToolsRoot = "/tools",
                    RuntimeCandidates = Array.Empty<string>(),
                };
            }
        }

        sealed class TempDirectory : IDisposable {
            public TempDirectory() {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "luluvx-viewmodel-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose() {
                try {
                    if (Directory.Exists(Path)) {
                        Directory.Delete(Path, recursive: true);
                    }
                } catch {
                }
            }
        }
    }
}
