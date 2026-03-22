using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.Rvc {
    // Deprecated product path note:
    // This runtime locator currently exists to support the frozen live-RVC prototype.
    // Preserve only the reusable parts while extracting dependency discovery behind
    // platform-neutral services for the personal-singer onboarding workflow.
    public class RvcModelInfo {
        public string Name { get; init; } = string.Empty;
        public string ModelPath { get; init; } = string.Empty;
        public override string ToString() => Name;
    }

    public class RvcRuntimeInfo {
        public string VendorSource { get; init; } = string.Empty;
        public string PythonExePath { get; init; } = string.Empty;
        public string HubertPath { get; init; } = string.Empty;
        public string RmvpePath { get; init; } = string.Empty;
        public string WeightRoot { get; init; } = string.Empty;
        public string IndexRoot { get; init; } = string.Empty;
        public string HelperScriptPath { get; init; } = string.Empty;
        public string BatchHelperScriptPath { get; init; } = string.Empty;
        public string ScratchRoot { get; init; } = string.Empty;
    }

    public interface IRvcRuntimeResolver {
        IReadOnlyList<RvcModelInfo> ListModels();
        string? ResolveModelPath(string? value);
        string? TryResolveModelDisplayName(string? value);
        string? TryResolveWeightsDirectory();
        string? TryResolveModelIndex(string modelPath);
        RvcRuntimeInfo ResolveRuntime();
        IReadOnlyList<string> GetRootCandidates();
    }

    public sealed class RvcRuntimeResolver : IRvcRuntimeResolver {
        const string EnvRoot = "LULUVX_RVC_ROOT";
        const string EnvPython = "LULUVX_RVC_PYTHON";
        const string EnvHubert = "LULUVX_RVC_HUBERT";
        const string EnvRmvpe = "LULUVX_RVC_RMVPE";
        const string EnvWeightRoot = "LULUVX_RVC_WEIGHT_ROOT";
        const string EnvIndexRoot = "LULUVX_RVC_INDEX_ROOT";

        readonly IProductEnvironment environment;
        readonly IRvcDependencyPaths dependencyPaths;
        readonly IRvcRuntimeLayout runtimeLayout;

        public RvcRuntimeResolver(
            IProductEnvironment? environment = null,
            IRvcDependencyPaths? dependencyPaths = null,
            IRvcRuntimeLayout? runtimeLayout = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.dependencyPaths = dependencyPaths ?? new RvcDependencyPaths(this.environment);
            this.runtimeLayout = runtimeLayout ?? new RvcRuntimeLayout(this.environment);
        }

        public IReadOnlyList<RvcModelInfo> ListModels() {
            var weightRoot = ResolveWeightRoot();
            if (string.IsNullOrWhiteSpace(weightRoot) || !Directory.Exists(weightRoot)) {
                return Array.Empty<RvcModelInfo>();
            }
            return Directory.EnumerateFiles(weightRoot, "*.pth", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => new RvcModelInfo {
                    Name = Path.GetFileNameWithoutExtension(path),
                    ModelPath = path,
                })
                .ToArray();
        }

        public string? ResolveModelPath(string? value) {
            if (string.IsNullOrWhiteSpace(value)) {
                return null;
            }
            if (File.Exists(value)) {
                return value;
            }
            var weightRoot = ResolveWeightRoot();
            if (!string.IsNullOrWhiteSpace(weightRoot)) {
                var combined = Path.Combine(weightRoot, value);
                if (File.Exists(combined)) {
                    return combined;
                }
                var nameOnly = Path.Combine(weightRoot, Path.GetFileName(value));
                if (File.Exists(nameOnly)) {
                    return nameOnly;
                }
            }
            return null;
        }

        public string? TryResolveModelDisplayName(string? value) {
            var path = ResolveModelPath(value);
            return path == null ? null : Path.GetFileNameWithoutExtension(path);
        }

        public string? TryResolveWeightsDirectory() {
            var weightRoot = ResolveWeightRoot();
            return string.IsNullOrWhiteSpace(weightRoot) || !Directory.Exists(weightRoot)
                ? null
                : weightRoot;
        }

        public string? TryResolveModelIndex(string modelPath) {
            var resolvedModelPath = ResolveModelPath(modelPath) ?? modelPath;
            var modelName = Path.GetFileNameWithoutExtension(resolvedModelPath);
            var modelDirectory = Path.GetDirectoryName(resolvedModelPath);
            if (!string.IsNullOrWhiteSpace(modelDirectory) && Directory.Exists(modelDirectory)) {
                var alongsideIndex = Directory.EnumerateFiles(modelDirectory, "*.index", SearchOption.TopDirectoryOnly)
                    .Where(path => Path.GetFileNameWithoutExtension(path)
                        .Contains(modelName, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(path => path.Length)
                    .FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(alongsideIndex)) {
                    return alongsideIndex;
                }
            }
            var indexRoot = ResolveIndexRoot();
            if (string.IsNullOrWhiteSpace(indexRoot) || !Directory.Exists(indexRoot)) {
                return null;
            }
            return Directory.EnumerateFiles(indexRoot, "*.index", SearchOption.AllDirectories)
                .Where(path => Path.GetFileNameWithoutExtension(path)
                    .Contains(modelName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path.Length)
                .FirstOrDefault();
        }

        public RvcRuntimeInfo ResolveRuntime() {
            var vendorSource = ResolveVendorSource();
            if (string.IsNullOrWhiteSpace(vendorSource) || !Directory.Exists(vendorSource)) {
                throw new DirectoryNotFoundException(
                    "RVC runtime root was not found. Install the bundled runtime or set LULUVX_RVC_ROOT.");
            }
            RvcRuntimeCompatibility.NormalizeRuntime(vendorSource);
            var pythonExe = ResolveExistingFile(GetPythonCandidates(vendorSource));
            var hubertPath = ResolveExistingFile(GetHubertCandidates(vendorSource));
            var rmvpePath = ResolveExistingFile(GetRmvpeCandidates(vendorSource));
            var weightRoot = ResolveExistingDirectory(GetWeightRootCandidates(vendorSource), required: false);
            var indexRoot = ResolveExistingDirectory(GetIndexRootCandidates(vendorSource), required: false);
            var helperScript = dependencyPaths.HelperScriptPath;
            if (!File.Exists(helperScript)) {
                throw new FileNotFoundException("Bundled RVC helper was not found.", helperScript);
            }
            var batchHelperScript = dependencyPaths.BatchHelperScriptPath;
            if (!File.Exists(batchHelperScript)) {
                throw new FileNotFoundException("Bundled RVC batch helper was not found.", batchHelperScript);
            }
            var scratchRoot = dependencyPaths.ScratchRoot;
            Directory.CreateDirectory(scratchRoot);
            return new RvcRuntimeInfo {
                VendorSource = vendorSource,
                PythonExePath = pythonExe,
                HubertPath = hubertPath,
                RmvpePath = rmvpePath,
                WeightRoot = weightRoot,
                IndexRoot = indexRoot,
                HelperScriptPath = helperScript,
                BatchHelperScriptPath = batchHelperScript,
                ScratchRoot = scratchRoot,
            };
        }

        public IReadOnlyList<string> GetRootCandidates() {
            return BuildRootCandidates()
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        string ResolveVendorSource() {
            return BuildRootCandidates()
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .FirstOrDefault(Directory.Exists)
                ?? string.Empty;
        }

        string ResolveWeightRoot() {
            var runtimeRoot = ResolveVendorSource();
            return ResolveExistingDirectory(GetWeightRootCandidates(runtimeRoot), required: false);
        }

        string ResolveIndexRoot() {
            var runtimeRoot = ResolveVendorSource();
            return ResolveExistingDirectory(GetIndexRootCandidates(runtimeRoot), required: false);
        }

        IEnumerable<string?> BuildRootCandidates() {
            yield return Environment.GetEnvironmentVariable(EnvRoot);
            foreach (var candidate in dependencyPaths.GetPackagedRuntimeCandidates()) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetPythonCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable(EnvPython);
            foreach (var candidate in runtimeLayout.GetPythonCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetHubertCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable(EnvHubert);
            foreach (var candidate in runtimeLayout.GetHubertCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetRmvpeCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable(EnvRmvpe);
            foreach (var candidate in runtimeLayout.GetRmvpeCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetWeightRootCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable(EnvWeightRoot);
            foreach (var candidate in runtimeLayout.GetWeightRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetIndexRootCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable(EnvIndexRoot);
            foreach (var candidate in runtimeLayout.GetIndexRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        static string ResolveExistingFile(IEnumerable<string?> candidates) {
            var file = candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .FirstOrDefault(File.Exists);
            if (file == null) {
                throw new FileNotFoundException("A required RVC runtime file was not found.");
            }
            return file;
        }

        static string ResolveExistingDirectory(IEnumerable<string?> candidates, bool required = true) {
            var directory = candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .FirstOrDefault(Directory.Exists);
            if (directory == null && required) {
                throw new DirectoryNotFoundException("A required RVC runtime directory was not found.");
            }
            return directory ?? string.Empty;
        }
    }

    public static class RvcRuntimeLocator {
        static IRvcRuntimeResolver resolver = new RvcRuntimeResolver();

        public static IRvcRuntimeResolver Resolver {
            get => resolver;
            set => resolver = value ?? throw new ArgumentNullException(nameof(value));
        }

        public static IReadOnlyList<RvcModelInfo> ListModels() => Resolver.ListModels();
        public static string? ResolveModelPath(string? value) => Resolver.ResolveModelPath(value);
        public static string? TryResolveModelDisplayName(string? value) => Resolver.TryResolveModelDisplayName(value);
        public static string? TryResolveWeightsDirectory() => Resolver.TryResolveWeightsDirectory();
        public static string? TryResolveModelIndex(string modelPath) => Resolver.TryResolveModelIndex(modelPath);
        public static RvcRuntimeInfo ResolveRuntime() => Resolver.ResolveRuntime();
        public static IReadOnlyList<string> GetRootCandidates() => Resolver.GetRootCandidates();
    }
}
