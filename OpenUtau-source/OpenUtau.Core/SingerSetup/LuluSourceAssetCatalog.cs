using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.SingerSetup {
    public sealed class LuluSourceAssetCatalog {
        readonly ISingerSetupPaths setupPaths;

        public LuluSourceAssetCatalog(ISingerSetupPaths? setupPaths = null) {
            this.setupPaths = setupPaths ?? new SingerSetupPaths();
        }

        public IReadOnlyList<string> EnumerateAllSamples(string? singerRoot = null) {
            var root = ResolveSingerRoot(singerRoot);
            if (!Directory.Exists(root)) {
                return Array.Empty<string>();
            }
            return Directory.EnumerateFiles(root, "*.wav", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        public IReadOnlyList<string> EnumerateRepresentativeSubset(
            string? singerRoot = null,
            int maxPerTopLevelDirectory = 2,
            int totalLimit = 24) {
            var root = ResolveSingerRoot(singerRoot);
            if (!Directory.Exists(root)) {
                return Array.Empty<string>();
            }
            var allSamples = EnumerateAllSamples(root);
            if (allSamples.Count == 0) {
                return Array.Empty<string>();
            }

            var grouped = allSamples
                .GroupBy(path => GetTopLevelGroup(root, path))
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);

            var subset = new List<string>(Math.Min(allSamples.Count, totalLimit));
            foreach (var group in grouped) {
                subset.AddRange(group
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .Take(Math.Max(1, maxPerTopLevelDirectory)));
                if (subset.Count >= totalLimit) {
                    break;
                }
            }

            if (subset.Count < totalLimit) {
                subset.AddRange(allSamples
                    .Where(path => !subset.Contains(path, StringComparer.OrdinalIgnoreCase))
                    .Take(totalLimit - subset.Count));
            }

            return subset.Take(totalLimit).ToArray();
        }

        string ResolveSingerRoot(string? singerRoot) {
            return string.IsNullOrWhiteSpace(singerRoot)
                ? setupPaths.GetBundledSingerPath(ProductDefaults.DefaultSingerId)
                : singerRoot;
        }

        static string GetTopLevelGroup(string root, string file) {
            var relative = Path.GetRelativePath(root, file);
            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return parts.Length > 1 ? parts[0] : ".";
        }
    }
}
