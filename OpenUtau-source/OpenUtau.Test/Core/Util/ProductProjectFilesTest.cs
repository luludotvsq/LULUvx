using System.IO;
using System.Linq;
using Xunit;

namespace OpenUtau.Core.Util {
    public class ProductProjectFilesTest {
        [Fact]
        public void EnsurePrimaryExtensionAddsLuluvxWhenMissing() {
            var path = ProductProjectFiles.EnsurePrimaryExtension(@"D:\Projects\demo");

            Assert.Equal(@"D:\Projects\demo.luluvx", path);
        }

        [Fact]
        public void EnsurePrimaryExtensionPreservesExistingExtension() {
            var path = ProductProjectFiles.EnsurePrimaryExtension(@"D:\Projects\demo.ustx");

            Assert.Equal(@"D:\Projects\demo.ustx", path);
        }

        [Fact]
        public void EnumerateTemplatesPrefersPrimaryExtensionForDuplicateTemplateNames() {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(root);
            try {
                File.WriteAllText(Path.Combine(root, "default.luluvx"), string.Empty);
                File.WriteAllText(Path.Combine(root, "default.ustx"), string.Empty);

                var files = ProductProjectFiles.EnumerateTemplates(root);

                Assert.Contains(Path.Combine(root, "default.luluvx"), files);
                Assert.DoesNotContain(Path.Combine(root, "default.ustx"), files);
            } finally {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void EnumerateTemplatesFallsBackToLegacyTemplateWhenPrimaryIsMissing() {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(root);
            try {
                File.WriteAllText(Path.Combine(root, "default.ustx"), string.Empty);

                var files = ProductProjectFiles.EnumerateTemplates(root);

                Assert.Contains(Path.Combine(root, "default.ustx"), files);
            } finally {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void EnumerateTemplatesPrefersUserTemplateRootsBeforeBundledRoots() {
            var userRoot = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var bundledRoot = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(userRoot);
            Directory.CreateDirectory(bundledRoot);
            try {
                var userTemplate = Path.Combine(userRoot, "default.ustx");
                var bundledTemplate = Path.Combine(bundledRoot, "default.luluvx");
                File.WriteAllText(userTemplate, string.Empty);
                File.WriteAllText(bundledTemplate, string.Empty);

                var files = ProductProjectFiles.EnumerateTemplates(new[] { userRoot, bundledRoot }).ToArray();

                Assert.Contains(userTemplate, files);
                Assert.DoesNotContain(bundledTemplate, files);
            } finally {
                Directory.Delete(userRoot, true);
                Directory.Delete(bundledRoot, true);
            }
        }

        [Fact]
        public void GetDefaultTemplateCandidatesReturnsRootsInPriorityOrder() {
            var userRoot = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var bundledRoot = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(userRoot);
            Directory.CreateDirectory(bundledRoot);
            try {
                var userLegacy = Path.Combine(userRoot, "default.ustx");
                var bundledPrimary = Path.Combine(bundledRoot, "default.luluvx");
                File.WriteAllText(userLegacy, string.Empty);
                File.WriteAllText(bundledPrimary, string.Empty);

                var candidates = ProductProjectFiles.GetDefaultTemplateCandidates(new[] { userRoot, bundledRoot }).ToArray();

                Assert.Equal(userLegacy, candidates[0]);
                Assert.Equal(bundledPrimary, candidates[1]);
            } finally {
                Directory.Delete(userRoot, true);
                Directory.Delete(bundledRoot, true);
            }
        }
    }
}
