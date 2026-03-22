using System;
using System.IO;
using System.Linq;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerPackageInstaller {
        readonly ISingerSetupPaths setupPaths;

        public SingerPackageInstaller(ISingerSetupPaths? setupPaths = null) {
            this.setupPaths = setupPaths ?? new SingerSetupPaths();
        }

        public string Install(string packageRoot, string preferredDirectoryName) {
            if (string.IsNullOrWhiteSpace(packageRoot) || !Directory.Exists(packageRoot)) {
                throw new DirectoryNotFoundException($"Singer package was not found: {packageRoot}");
            }
            Directory.CreateDirectory(setupPaths.InstalledSingerRoot);
            var installDirectoryName = string.IsNullOrWhiteSpace(preferredDirectoryName)
                ? ResolveInstallDirectoryName(preferredDirectoryName)
                : SanitizeDirectoryName(preferredDirectoryName);
            if (string.IsNullOrWhiteSpace(installDirectoryName)) {
                installDirectoryName = ResolveInstallDirectoryName("Personal Singer");
            }
            var installPath = Path.Combine(setupPaths.InstalledSingerRoot, installDirectoryName);
            CopyDirectory(packageRoot, installPath);
            return installPath;
        }

        public string ResolveInstallDirectoryName(string preferredDirectoryName) {
            var baseName = SanitizeDirectoryName(preferredDirectoryName);
            if (string.IsNullOrWhiteSpace(baseName)) {
                baseName = "Personal Singer";
            }
            var candidate = baseName;
            var suffix = 2;
            while (Directory.Exists(Path.Combine(setupPaths.InstalledSingerRoot, candidate))) {
                candidate = $"{baseName} {suffix}";
                suffix++;
            }
            return candidate;
        }

        static string SanitizeDirectoryName(string value) {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Concat(value.Where(ch => !invalid.Contains(ch))).Trim();
        }

        static void CopyDirectory(string sourceRoot, string targetRoot) {
            Directory.CreateDirectory(targetRoot);
            foreach (var directory in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourceRoot, directory);
                Directory.CreateDirectory(Path.Combine(targetRoot, relativePath));
            }
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourceRoot, file);
                var destination = Path.Combine(targetRoot, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, true);
            }
        }
    }
}
