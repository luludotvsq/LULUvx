using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Classic;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerPackageBuildRequest {
        public string SourceSingerRoot { get; init; } = string.Empty;
        public string TargetPackageRoot { get; init; } = string.Empty;
        public string SingerName { get; init; } = string.Empty;
        public string? PortraitPath { get; init; }
    }

    public sealed class SingerPackageBuilder {
        public void CreatePackageSkeleton(SingerPackageBuildRequest request) {
            if (string.IsNullOrWhiteSpace(request.SourceSingerRoot) || !Directory.Exists(request.SourceSingerRoot)) {
                throw new DirectoryNotFoundException($"Source singer root was not found: {request.SourceSingerRoot}");
            }
            if (string.IsNullOrWhiteSpace(request.TargetPackageRoot)) {
                throw new ArgumentException("A target package root is required.", nameof(request));
            }
            if (string.IsNullOrWhiteSpace(request.SingerName)) {
                throw new ArgumentException("A singer name is required.", nameof(request));
            }

            CopyDirectory(request.SourceSingerRoot, request.TargetPackageRoot);
            ApplyMetadata(request);
        }

        public void RefreshPackageMetadata(SingerPackageBuildRequest request) {
            if (string.IsNullOrWhiteSpace(request.TargetPackageRoot) || !Directory.Exists(request.TargetPackageRoot)) {
                throw new DirectoryNotFoundException($"Target package root was not found: {request.TargetPackageRoot}");
            }
            if (string.IsNullOrWhiteSpace(request.SingerName)) {
                throw new ArgumentException("A singer name is required.", nameof(request));
            }

            ApplyMetadata(request);
        }

        public void DeleteSourceFrqCompanions(IEnumerable<string> convertedWavs) {
            foreach (var wavPath in convertedWavs.Where(path => !string.IsNullOrWhiteSpace(path))) {
                var frqPath = VoicebankFiles.GetFrqFile(wavPath);
                if (File.Exists(frqPath)) {
                    File.Delete(frqPath);
                }
            }
        }

        void ApplyMetadata(SingerPackageBuildRequest request) {
            var portraitFileName = ResolvePortraitFileName(request);
            if (!string.IsNullOrWhiteSpace(request.PortraitPath)) {
                DeletePortraitVariants(request.TargetPackageRoot, portraitFileName);
                File.Copy(
                    request.PortraitPath,
                    Path.Combine(request.TargetPackageRoot, portraitFileName),
                    true);
            }

            File.WriteAllLines(
                Path.Combine(request.TargetPackageRoot, VoicebankLoader.kCharTxt),
                new[] {
                    $"name={request.SingerName}",
                    $"image={portraitFileName}",
                },
                new UTF8Encoding(false));

            var configPath = Path.Combine(request.TargetPackageRoot, VoicebankLoader.kCharYaml);
            VoicebankConfig config;
            if (File.Exists(configPath)) {
                using var stream = File.OpenRead(configPath);
                config = VoicebankConfig.Load(stream);
            } else {
                config = new VoicebankConfig {
                    TextFileEncoding = "utf-8",
                };
            }
            config.Name = request.SingerName;
            config.LocalizedNames = new Dictionary<string, string>();
            config.Image = portraitFileName;
            config.Portrait = portraitFileName;
            config.Author = string.Empty;
            config.Voice = string.Empty;
            config.Web = string.Empty;
            config.Version = string.Empty;
            config.Sample = string.Empty;
            config.SingerType = "Classic";
            config.TextFileEncoding = string.IsNullOrWhiteSpace(config.TextFileEncoding)
                ? "utf-8"
                : config.TextFileEncoding;
            using (var stream = File.Create(configPath)) {
                config.Save(stream);
            }

            DeleteIfExists(Path.Combine(request.TargetPackageRoot, "README.txt"));
            DeleteIfExists(Path.Combine(request.TargetPackageRoot, "SOURCE_README.txt"));
            DeleteIfExists(Path.Combine(request.TargetPackageRoot, "NOTICE.txt"));
            DeleteIfExists(Path.Combine(request.TargetPackageRoot, "license.txt"));
            DeleteIfExists(Path.Combine(request.TargetPackageRoot, "LICENSE.txt"));
        }

        static string ResolvePortraitFileName(SingerPackageBuildRequest request) {
            if (!string.IsNullOrWhiteSpace(request.PortraitPath)) {
                if (!File.Exists(request.PortraitPath)) {
                    throw new FileNotFoundException(
                        "The portrait used for singer packaging was not found.",
                        request.PortraitPath);
                }
                return $"portrait{Path.GetExtension(request.PortraitPath)}";
            }

            var existingPortrait = Directory.EnumerateFiles(request.TargetPackageRoot, "portrait.*", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName)
                .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
            return existingPortrait ?? "portrait.jpg";
        }

        static void DeletePortraitVariants(string targetPackageRoot, string keepFileName) {
            foreach (var file in Directory.EnumerateFiles(targetPackageRoot, "portrait.*", SearchOption.TopDirectoryOnly)) {
                if (string.Equals(Path.GetFileName(file), keepFileName, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                File.Delete(file);
            }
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

        static void DeleteIfExists(string path) {
            if (File.Exists(path)) {
                File.Delete(path);
            }
        }
    }
}
