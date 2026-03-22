using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.Platform {
    public interface IFfmpegLocator {
        string? TryResolve();
    }

    public sealed class FfmpegLocator : IFfmpegLocator {
        readonly IProductEnvironment environment;
        readonly IRvcDependencyPaths dependencyPaths;
        readonly IRvcRuntimeLayout runtimeLayout;
        readonly Func<string, string?> whereIs;

        public FfmpegLocator(
            IProductEnvironment? environment = null,
            IRvcDependencyPaths? dependencyPaths = null,
            IRvcRuntimeLayout? runtimeLayout = null,
            Func<string, string?>? whereIs = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.dependencyPaths = dependencyPaths ?? new RvcDependencyPaths(this.environment);
            this.runtimeLayout = runtimeLayout ?? new RvcRuntimeLayout(this.environment);
            this.whereIs = whereIs ?? OS.WhereIs;
        }

        public string? TryResolve() {
            foreach (var candidate in GetCandidates()) {
                if (string.IsNullOrWhiteSpace(candidate)) {
                    continue;
                }
                if (File.Exists(candidate)) {
                    return candidate;
                }
            }
            return null;
        }

        IEnumerable<string?> GetCandidates() {
            var envPath = Environment.GetEnvironmentVariable("LULUVX_FFMPEG");
            if (!string.IsNullOrWhiteSpace(envPath)) {
                yield return envPath;
            }

            var rvcRoot = Environment.GetEnvironmentVariable("LULUVX_RVC_ROOT");
            if (!string.IsNullOrWhiteSpace(rvcRoot)) {
                foreach (var candidate in runtimeLayout.GetFfmpegCandidates(rvcRoot)) {
                    yield return candidate;
                }
            }

            foreach (var runtimeRoot in dependencyPaths.GetPackagedRuntimeCandidates()) {
                foreach (var candidate in runtimeLayout.GetFfmpegCandidates(runtimeRoot)) {
                    yield return candidate;
                }
            }

            foreach (var relative in GetStandalonePackagedCandidates()) {
                yield return Path.Combine(environment.DependencyPath, relative);
                yield return Path.Combine(environment.RootPath, "Dependencies", relative);
            }

            yield return whereIs(environment.Platform == ProductPlatformKind.Windows ? "ffmpeg.exe" : "ffmpeg");
        }

        IEnumerable<string> GetStandalonePackagedCandidates() {
            if (environment.Platform == ProductPlatformKind.Windows) {
                yield return Path.Combine("Ffmpeg", "ffmpeg.exe");
                yield return Path.Combine("ffmpeg", "ffmpeg.exe");
            } else {
                yield return Path.Combine("Ffmpeg", "ffmpeg");
                yield return Path.Combine("ffmpeg", "ffmpeg");
                yield return Path.Combine("Ffmpeg", "bin", "ffmpeg");
                yield return Path.Combine("ffmpeg", "bin", "ffmpeg");
            }
        }
    }
}
