using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenUtau.Core.Util {
    public static class ProductProjectFiles {
        public const string PrimaryExtension = ".luluvx";
        public const string LegacyExtension = ".ustx";
        public static readonly IReadOnlyList<string> OpenExtensions = new[] { PrimaryExtension, LegacyExtension };

        public static string? EnsurePrimaryExtension(string? path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return path;
            }
            return string.IsNullOrEmpty(Path.GetExtension(path))
                ? $"{path}{PrimaryExtension}"
                : path;
        }

        public static bool IsProjectExtension(string extension) {
            if (string.IsNullOrWhiteSpace(extension)) {
                return false;
            }
            return OpenExtensions.Contains(extension.ToLowerInvariant());
        }

        public static IEnumerable<string> EnumerateTemplates(string templatesPath) {
            return EnumerateTemplates(new[] { templatesPath });
        }

        public static IEnumerable<string> EnumerateTemplates(IEnumerable<string> templatesPaths) {
            var preferredTemplates = new Dictionary<string, string>();
            foreach (var templatesPath in templatesPaths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct()) {
                if (!Directory.Exists(templatesPath)) {
                    continue;
                }
                foreach (var file in EnumerateTemplatesInDirectory(templatesPath)) {
                    var baseName = Path.GetFileNameWithoutExtension(file);
                    if (!preferredTemplates.ContainsKey(baseName)) {
                        preferredTemplates[baseName] = file;
                    }
                }
            }
            foreach (var file in preferredTemplates.Values.OrderBy(path => path)) {
                yield return file;
            }
        }

        static IEnumerable<string> EnumerateTemplatesInDirectory(string templatesPath) {
            var preferredTemplates = new Dictionary<string, string>();
            foreach (var extension in OpenExtensions) {
                foreach (var file in Directory.GetFiles(templatesPath, $"*{extension}")) {
                    var baseName = Path.GetFileNameWithoutExtension(file);
                    if (!preferredTemplates.ContainsKey(baseName) || extension == PrimaryExtension) {
                        preferredTemplates[baseName] = file;
                    }
                }
            }
            return preferredTemplates.Values;
        }

        public static string GetDefaultTemplatePath(string templatesPath) {
            return Path.Combine(templatesPath, $"default{PrimaryExtension}");
        }

        public static IEnumerable<string> GetDefaultTemplateCandidates(IEnumerable<string> templateRoots) {
            foreach (var root in templateRoots
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct()) {
                foreach (var extension in OpenExtensions) {
                    var candidate = Path.Combine(root, $"default{extension}");
                    if (File.Exists(candidate)) {
                        yield return candidate;
                    }
                }
            }
        }

        public static string GetBackupPath(string dir, string fileNameWithoutExtension) {
            return Path.Join(dir, $"{fileNameWithoutExtension}-backup{PrimaryExtension}");
        }

        public static string GetAutosavePath(string dir, string fileNameWithoutExtension) {
            return Path.Join(dir, $"{fileNameWithoutExtension}-autosave{PrimaryExtension}");
        }

        public static string GetRecoveredOriginalPath(string recoveredPath) {
            return recoveredPath
                .Replace($"-autosave{PrimaryExtension}", PrimaryExtension)
                .Replace($"-backup{PrimaryExtension}", PrimaryExtension)
                .Replace($"-autosave{LegacyExtension}", LegacyExtension)
                .Replace($"-backup{LegacyExtension}", LegacyExtension);
        }
    }
}
