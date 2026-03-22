using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;

namespace OpenUtau.Core.Rvc {
    public interface IRvcDependencyPaths {
        string HelperScriptPath { get; }
        string BatchHelperScriptPath { get; }
        string ScratchRoot { get; }
        IReadOnlyList<string> GetPackagedRuntimeCandidates();
    }

    public sealed class RvcDependencyPaths : IRvcDependencyPaths {
        readonly IProductEnvironment environment;

        public RvcDependencyPaths(IProductEnvironment? environment = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
        }

        public string HelperScriptPath => ResolveFirstExistingOrDefault(GetHelperScriptCandidates());
        public string BatchHelperScriptPath => ResolveFirstExistingOrDefault(GetBatchHelperScriptCandidates());
        public string ScratchRoot => Path.Combine(environment.CachePath, "Rvc");

        public IReadOnlyList<string> GetPackagedRuntimeCandidates() {
            return BuildPackagedRuntimeCandidates()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        IReadOnlyList<string> GetHelperScriptCandidates() {
            return BuildHelperScriptCandidates()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        IReadOnlyList<string> GetBatchHelperScriptCandidates() {
            return BuildBatchHelperScriptCandidates()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        IEnumerable<string> BuildPackagedRuntimeCandidates() {
            yield return Path.Combine(environment.DependencyPath, "Rvc");
            yield return Path.Combine(environment.RootPath, "Dependencies", "Rvc");
            yield return Path.Combine(environment.RootPath, "Tools", "RvcRuntime");
            yield return Path.Combine(environment.RootPath, "RvcRuntime");
            if (environment.Platform != ProductPlatformKind.Windows) {
                foreach (var resourceRoot in GetBundleResourceRoots()) {
                    yield return Path.Combine(resourceRoot, "Dependencies", "Rvc");
                    yield return Path.Combine(resourceRoot, "Tools", "RvcRuntime");
                    yield return Path.Combine(resourceRoot, "RvcRuntime");
                }
            }
        }

        IEnumerable<string> BuildHelperScriptCandidates() {
            yield return Path.Combine(environment.RootPath, "Tools", "Rvc", "run-rvc-infer.py");
            yield return Path.Combine(environment.DependencyPath, "Rvc", "run-rvc-infer.py");
            yield return Path.Combine(environment.RootPath, "Dependencies", "Rvc", "run-rvc-infer.py");
            yield return Path.Combine(environment.RootPath, "Tools", "RvcRuntime", "run-rvc-infer.py");
            yield return Path.Combine(environment.RootPath, "RvcRuntime", "run-rvc-infer.py");
            if (environment.Platform != ProductPlatformKind.Windows) {
                foreach (var resourceRoot in GetBundleResourceRoots()) {
                    yield return Path.Combine(resourceRoot, "Tools", "Rvc", "run-rvc-infer.py");
                    yield return Path.Combine(resourceRoot, "Dependencies", "Rvc", "run-rvc-infer.py");
                    yield return Path.Combine(resourceRoot, "Tools", "RvcRuntime", "run-rvc-infer.py");
                    yield return Path.Combine(resourceRoot, "RvcRuntime", "run-rvc-infer.py");
                }
            }
        }

        IEnumerable<string> BuildBatchHelperScriptCandidates() {
            yield return Path.Combine(environment.RootPath, "Tools", "Rvc", "run-rvc-batch-infer.py");
            yield return Path.Combine(environment.DependencyPath, "Rvc", "run-rvc-batch-infer.py");
            yield return Path.Combine(environment.RootPath, "Dependencies", "Rvc", "run-rvc-batch-infer.py");
            yield return Path.Combine(environment.RootPath, "Tools", "RvcRuntime", "run-rvc-batch-infer.py");
            yield return Path.Combine(environment.RootPath, "RvcRuntime", "run-rvc-batch-infer.py");
            if (environment.Platform != ProductPlatformKind.Windows) {
                foreach (var resourceRoot in GetBundleResourceRoots()) {
                    yield return Path.Combine(resourceRoot, "Tools", "Rvc", "run-rvc-batch-infer.py");
                    yield return Path.Combine(resourceRoot, "Dependencies", "Rvc", "run-rvc-batch-infer.py");
                    yield return Path.Combine(resourceRoot, "Tools", "RvcRuntime", "run-rvc-batch-infer.py");
                    yield return Path.Combine(resourceRoot, "RvcRuntime", "run-rvc-batch-infer.py");
                }
            }
        }

        IEnumerable<string> GetBundleResourceRoots() {
            yield return Path.GetFullPath(Path.Combine(environment.RootPath, "..", "Resources"));
            yield return Path.GetFullPath(Path.Combine(environment.RootPath, "..", "..", "Resources"));
        }

        static string ResolveFirstExistingOrDefault(IReadOnlyList<string> candidates) {
            return candidates.FirstOrDefault(File.Exists)
                ?? candidates.FirstOrDefault()
                ?? string.Empty;
        }
    }
}
