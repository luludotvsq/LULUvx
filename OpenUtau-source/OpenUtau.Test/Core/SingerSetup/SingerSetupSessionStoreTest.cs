#nullable enable
using System;
using System.IO;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class SingerSetupSessionStoreTest : IDisposable {
        readonly string tempRoot;

        public SingerSetupSessionStoreTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-session-store-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void CreateSessionUsesConfiguredSetupDataRoot() {
            var setupPaths = new StubSingerSetupPaths(
                Path.Combine(tempRoot, "SingerSetupData"),
                Path.Combine(tempRoot, "InstalledSingers"));
            var store = new SingerSetupSessionStore(setupPaths: setupPaths);

            var session = store.CreateSession();

            Assert.StartsWith(setupPaths.SetupDataRoot, store.RootPath, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith(Path.Combine(setupPaths.SetupDataRoot, "sessions"), session.WorkingDirectory, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(store.GetSessionFilePath(session.SessionId)));
            Assert.True(Directory.Exists(session.WorkingDirectory));
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        sealed class StubSingerSetupPaths : ISingerSetupPaths {
            public StubSingerSetupPaths(string setupDataRoot, string installedSingerRoot) {
                SetupDataRoot = setupDataRoot;
                InstalledSingerRoot = installedSingerRoot;
            }

            public string SetupDataRoot { get; }
            public string InstalledSingerRoot { get; }

            public string GetBundledSingerPath(string singerId) => string.Empty;
        }
    }
}
