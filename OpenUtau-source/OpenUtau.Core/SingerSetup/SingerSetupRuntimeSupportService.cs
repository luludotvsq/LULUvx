using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupRuntimePaths {
        public string DependencyRoot { get; init; } = string.Empty;
        public string PreferredRuntimeRoot { get; init; } = string.Empty;
        public string HelperToolsRoot { get; init; } = string.Empty;
        public IReadOnlyList<string> RuntimeCandidates { get; init; } = Array.Empty<string>();
    }

    public interface ISingerSetupRuntimeSupportService {
        SingerSetupRuntimePaths GetPaths();
    }

    public sealed class SingerSetupRuntimeSupportService : ISingerSetupRuntimeSupportService {
        readonly IProductEnvironment environment;
        readonly IRvcDependencyPaths dependencyPaths;

        public SingerSetupRuntimeSupportService(
            IProductEnvironment? environment = null,
            IRvcDependencyPaths? dependencyPaths = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.dependencyPaths = dependencyPaths ?? new RvcDependencyPaths(this.environment);
        }

        public SingerSetupRuntimePaths GetPaths() {
            var runtimeCandidates = dependencyPaths.GetPackagedRuntimeCandidates()
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var preferredRuntimeRoot = runtimeCandidates.FirstOrDefault()
                ?? Path.Combine(environment.DependencyPath, "Rvc");
            return new SingerSetupRuntimePaths {
                DependencyRoot = environment.DependencyPath,
                PreferredRuntimeRoot = preferredRuntimeRoot,
                HelperToolsRoot = Path.GetDirectoryName(dependencyPaths.HelperScriptPath)
                    ?? Path.Combine(environment.RootPath, "Tools", "Rvc"),
                RuntimeCandidates = runtimeCandidates,
            };
        }
    }
}
