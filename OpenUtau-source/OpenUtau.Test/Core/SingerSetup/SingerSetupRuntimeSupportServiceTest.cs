#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class SingerSetupRuntimeSupportServiceTest {
        [Fact]
        public void GetPathsReturnsProductAwareRuntimeLocations() {
            var service = new SingerSetupRuntimeSupportService(
                environment: new StubEnvironment(),
                dependencyPaths: new StubDependencyPaths(
                    helperScriptPath: "/app/Tools/Rvc/run-rvc-infer.py",
                    batchHelperScriptPath: "/app/Tools/Rvc/run-rvc-batch-infer.py",
                    runtimeCandidates: new[] { "/data/Dependencies/Rvc", "/app/Dependencies/Rvc" }));

            var paths = service.GetPaths();

            Assert.Equal("/data/Dependencies", paths.DependencyRoot);
            Assert.Equal("/data/Dependencies/Rvc", paths.PreferredRuntimeRoot);
            Assert.Equal(
                NormalizePath("/app/Tools/Rvc"),
                NormalizePath(paths.HelperToolsRoot));
            Assert.Equal(2, paths.RuntimeCandidates.Count);
        }

        [Fact]
        public void GetPathsFallsBackToDependencyFolderWhenNoCandidatesExist() {
            var service = new SingerSetupRuntimeSupportService(
                environment: new StubEnvironment(),
                dependencyPaths: new StubDependencyPaths(
                    helperScriptPath: "/app/Tools/Rvc/run-rvc-infer.py",
                    batchHelperScriptPath: "/app/Tools/Rvc/run-rvc-batch-infer.py",
                    runtimeCandidates: Array.Empty<string>()));

            var paths = service.GetPaths();

            Assert.Equal(
                NormalizePath("/data/Dependencies/Rvc"),
                NormalizePath(paths.PreferredRuntimeRoot));
            Assert.Empty(paths.RuntimeCandidates);
        }

        static string NormalizePath(string path) {
            return path.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
        }

        sealed class StubEnvironment : IProductEnvironment {
            public ProductPlatformKind Platform => ProductPlatformKind.MacOS;
            public string RootPath => "/app";
            public string DataPath => "/data";
            public string CachePath => "/cache";
            public string DependencyPath => "/data/Dependencies";
        }

        sealed class StubDependencyPaths : IRvcDependencyPaths {
            readonly IReadOnlyList<string> runtimeCandidates;

            public StubDependencyPaths(string helperScriptPath, string batchHelperScriptPath, IReadOnlyList<string> runtimeCandidates) {
                HelperScriptPath = helperScriptPath;
                BatchHelperScriptPath = batchHelperScriptPath;
                this.runtimeCandidates = runtimeCandidates;
            }

            public string HelperScriptPath { get; }
            public string BatchHelperScriptPath { get; }
            public string ScratchRoot => "/cache/Rvc";

            public IReadOnlyList<string> GetPackagedRuntimeCandidates() => runtimeCandidates;
        }
    }
}
