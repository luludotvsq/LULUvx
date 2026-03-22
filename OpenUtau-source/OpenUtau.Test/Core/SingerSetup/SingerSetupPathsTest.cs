#nullable enable
using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class SingerSetupPathsTest {
        [Fact]
        public void UsesProductEnvironmentForSetupDataRoot() {
            var paths = new SingerSetupPaths(
                environment: new StubEnvironment(ProductPlatformKind.MacOS),
                installLocationProvider: new StubInstallLocationProvider("/installed/singers", "/bundled/LULU"));

            Assert.Equal(
                NormalizePath("/Users/test/Library/Application Support/LULUvx/SingerSetup"),
                NormalizePath(paths.SetupDataRoot));
        }

        [Fact]
        public void UsesInstallLocationProviderForSingerRoots() {
            var paths = new SingerSetupPaths(
                environment: new StubEnvironment(ProductPlatformKind.Windows),
                installLocationProvider: new StubInstallLocationProvider(@"D:\Voices", @"D:\App\Singers\LULU"));

            Assert.Equal(NormalizePath(@"D:\Voices"), NormalizePath(paths.InstalledSingerRoot));
            Assert.Equal(NormalizePath(@"D:\App\Singers\LULU"), NormalizePath(paths.GetBundledSingerPath("LULU")));
        }

        static string NormalizePath(string path) {
            return path.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
        }

        sealed class StubEnvironment : IProductEnvironment {
            readonly ProductPlatformKind platform;

            public StubEnvironment(ProductPlatformKind platform) {
                this.platform = platform;
            }

            public ProductPlatformKind Platform => platform;
            public string RootPath => platform == ProductPlatformKind.Windows ? @"D:\LULUvx" : "/Applications/LULUvx";
            public string DataPath => platform == ProductPlatformKind.Windows
                ? @"D:\Users\Test\AppData\Local\LULUvx"
                : "/Users/test/Library/Application Support/LULUvx";
            public string CachePath => Path.Combine(DataPath, "Cache");
            public string DependencyPath => Path.Combine(DataPath, "Dependencies");
        }

        sealed class StubInstallLocationProvider : ISingerInstallLocationProvider {
            readonly string bundledSingerPath;

            public StubInstallLocationProvider(string installedSingerRoot, string bundledSingerPath) {
                InstalledSingerRoot = installedSingerRoot;
                this.bundledSingerPath = bundledSingerPath;
            }

            public string InstalledSingerRoot { get; }

            public string GetBundledSingerPath(string singerId) => bundledSingerPath;
        }
    }
}
