using System;
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupRuntimeProvisioningStatus {
        public string TargetRuntimeRoot { get; init; } = string.Empty;
        public string BundledRuntimeRoot { get; init; } = string.Empty;
        public bool RuntimeInstalled { get; init; }
        public bool CanProvisionFromBundle { get; init; }
        public string Summary { get; init; } = string.Empty;
    }

    public interface ISingerSetupRuntimeProvisioningService {
        SingerSetupRuntimeProvisioningStatus GetStatus();
        SingerSetupRuntimeProvisioningStatus EnsureRuntimeAvailable(bool overwrite = false);
    }

    public sealed class SingerSetupRuntimeProvisioningService : ISingerSetupRuntimeProvisioningService {
        readonly IProductEnvironment environment;
        readonly IRvcDependencyPaths dependencyPaths;
        readonly StringComparison pathComparison;

        public SingerSetupRuntimeProvisioningService(
            IProductEnvironment? environment = null,
            IRvcDependencyPaths? dependencyPaths = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.dependencyPaths = dependencyPaths ?? new RvcDependencyPaths(this.environment);
            pathComparison = this.environment.Platform == ProductPlatformKind.Windows
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
        }

        public SingerSetupRuntimeProvisioningStatus GetStatus() {
            var targetRuntimeRoot = Normalize(Path.Combine(environment.DependencyPath, "Rvc"));
            var runtimeInstalled = LooksLikeRuntimeRoot(targetRuntimeRoot);
            var bundledRuntimeRoot = dependencyPaths.GetPackagedRuntimeCandidates()
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(Normalize)
                .FirstOrDefault(path =>
                    !string.Equals(path, targetRuntimeRoot, pathComparison) &&
                    LooksLikeRuntimeRoot(path))
                ?? string.Empty;
            var canProvision = !runtimeInstalled && !string.IsNullOrWhiteSpace(bundledRuntimeRoot);

            return new SingerSetupRuntimeProvisioningStatus {
                TargetRuntimeRoot = targetRuntimeRoot,
                BundledRuntimeRoot = bundledRuntimeRoot,
                RuntimeInstalled = runtimeInstalled,
                CanProvisionFromBundle = canProvision,
                Summary = BuildSummary(runtimeInstalled, canProvision, targetRuntimeRoot),
            };
        }

        public SingerSetupRuntimeProvisioningStatus EnsureRuntimeAvailable(bool overwrite = false) {
            var status = GetStatus();
            if (status.RuntimeInstalled && !overwrite) {
                RvcRuntimeCompatibility.NormalizeRuntime(status.TargetRuntimeRoot);
                EnsureExpectedDirectories(status.TargetRuntimeRoot);
                return GetStatus();
            }
            if (string.IsNullOrWhiteSpace(status.BundledRuntimeRoot) || !Directory.Exists(status.BundledRuntimeRoot)) {
                throw new DirectoryNotFoundException(
                    "Bundled singer setup tools were not found, so LULUvx could not prepare the local runtime.");
            }
            CopyDirectory(status.BundledRuntimeRoot, status.TargetRuntimeRoot, overwrite: true);
            RvcRuntimeCompatibility.NormalizeRuntime(status.TargetRuntimeRoot);
            EnsureExpectedDirectories(status.TargetRuntimeRoot);
            return GetStatus();
        }

        static string BuildSummary(bool runtimeInstalled, bool canProvision, string targetRuntimeRoot) {
            if (runtimeInstalled) {
                return "Singer setup tools are already available for this user profile.";
            }
            if (canProvision) {
                return $"LULUvx can prepare the packaged singer setup tools in {targetRuntimeRoot}.";
            }
            return "Singer setup tools are not installed yet, and no packaged runtime was found to prepare them automatically.";
        }

        static bool LooksLikeRuntimeRoot(string path) {
            return Directory.Exists(path) && (
                Directory.Exists(Path.Combine(path, "configs")) ||
                Directory.Exists(Path.Combine(path, "i18n")) ||
                Directory.Exists(Path.Combine(path, "assets")) ||
                Directory.Exists(Path.Combine(path, "weights")) ||
                Directory.Exists(Path.Combine(path, "logs")) ||
                File.Exists(Path.Combine(path, "run-rvc-infer.py")));
        }

        static void EnsureExpectedDirectories(string runtimeRoot) {
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "weights"));
        }

        static void CopyDirectory(string sourceRoot, string targetRoot, bool overwrite) {
            Directory.CreateDirectory(targetRoot);
            foreach (var directory in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourceRoot, directory);
                Directory.CreateDirectory(Path.Combine(targetRoot, relativePath));
            }
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)) {
                var relativePath = Path.GetRelativePath(sourceRoot, file);
                var destination = Path.Combine(targetRoot, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite);
            }
        }

        static string Normalize(string path) {
            return Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}
