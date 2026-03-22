#nullable enable
using System;
using System.IO;
using System.Linq;
using NAudio.Wave;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class LuluSourceAssetCatalogTest : IDisposable {
        readonly string tempRoot;

        public LuluSourceAssetCatalogTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-lulu-catalog-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void EnumerateAllSamplesUsesConfiguredBundledSingerRoot() {
            var bundledRoot = Path.Combine(tempRoot, "BundledLulu");
            WriteWave(Path.Combine(bundledRoot, "A3", "a.wav"));
            WriteWave(Path.Combine(bundledRoot, "Power", "b.wav"));
            var setupPaths = new StubSingerSetupPaths(
                Path.Combine(tempRoot, "SingerSetupData"),
                Path.Combine(tempRoot, "InstalledSingers"),
                bundledRoot);
            var catalog = new LuluSourceAssetCatalog(setupPaths);

            var samples = catalog.EnumerateAllSamples();

            Assert.Equal(2, samples.Count);
            Assert.All(samples, sample => Assert.StartsWith(bundledRoot, sample, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void EnumerateRepresentativeSubsetKeepsTopLevelCoverage() {
            var bundledRoot = Path.Combine(tempRoot, "BundledLulu");
            WriteWave(Path.Combine(bundledRoot, "A3", "a.wav"));
            WriteWave(Path.Combine(bundledRoot, "A3", "b.wav"));
            WriteWave(Path.Combine(bundledRoot, "Power", "c.wav"));
            WriteWave(Path.Combine(bundledRoot, "Whisper", "d.wav"));
            var setupPaths = new StubSingerSetupPaths(
                Path.Combine(tempRoot, "SingerSetupData"),
                Path.Combine(tempRoot, "InstalledSingers"),
                bundledRoot);
            var catalog = new LuluSourceAssetCatalog(setupPaths);

            var subset = catalog.EnumerateRepresentativeSubset(maxPerTopLevelDirectory: 1, totalLimit: 3);
            var groups = subset
                .Select(path => Path.GetRelativePath(bundledRoot, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Assert.Equal(3, subset.Count);
            Assert.Contains("A3", groups);
            Assert.Contains("Power", groups);
            Assert.Contains("Whisper", groups);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        static void WriteWave(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1));
            writer.Write(new byte[44100 / 10 * 2], 0, 44100 / 10 * 2);
        }

        sealed class StubSingerSetupPaths : ISingerSetupPaths {
            readonly string bundledSingerRoot;

            public StubSingerSetupPaths(string setupDataRoot, string installedSingerRoot, string bundledSingerRoot) {
                SetupDataRoot = setupDataRoot;
                InstalledSingerRoot = installedSingerRoot;
                this.bundledSingerRoot = bundledSingerRoot;
            }

            public string SetupDataRoot { get; }
            public string InstalledSingerRoot { get; }

            public string GetBundledSingerPath(string singerId) => bundledSingerRoot;
        }
    }
}
