using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Platform;

namespace OpenUtau.Core.Rvc {
    public interface IRvcRuntimeLayout {
        IReadOnlyList<string> GetPythonCandidates(string runtimeRoot);
        IReadOnlyList<string> GetFfmpegCandidates(string runtimeRoot);
        IReadOnlyList<string> GetHubertCandidates(string runtimeRoot);
        IReadOnlyList<string> GetRmvpeCandidates(string runtimeRoot);
        IReadOnlyList<string> GetWeightRootCandidates(string runtimeRoot);
        IReadOnlyList<string> GetIndexRootCandidates(string runtimeRoot);
        IReadOnlyList<string> GetLogRootCandidates(string runtimeRoot);
        IReadOnlyList<string> GetConfigRootCandidates(string runtimeRoot);
        IReadOnlyList<string> GetMuteRootCandidates(string runtimeRoot);
        IReadOnlyList<string> GetScriptCandidates(string runtimeRoot, string scriptName);
    }

    public sealed class RvcRuntimeLayout : IRvcRuntimeLayout {
        readonly IProductEnvironment environment;

        public RvcRuntimeLayout(IProductEnvironment? environment = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
        }

        public IReadOnlyList<string> GetPythonCandidates(string runtimeRoot) {
            if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                return new string[0];
            }
            if (environment.Platform == ProductPlatformKind.Windows) {
                return new[] {
                    Path.Combine(runtimeRoot, "runtime", "python.exe"),
                    Path.Combine(runtimeRoot, "runtime", "bin", "python.exe"),
                    Path.Combine(runtimeRoot, "python", "python.exe"),
                    Path.Combine(runtimeRoot, "venv", "Scripts", "python.exe"),
                };
            }
            return new[] {
                Path.Combine(runtimeRoot, "runtime", "python"),
                Path.Combine(runtimeRoot, "runtime", "bin", "python"),
                Path.Combine(runtimeRoot, "runtime", "bin", "python3"),
                Path.Combine(runtimeRoot, "python", "bin", "python"),
                Path.Combine(runtimeRoot, "python", "bin", "python3"),
                Path.Combine(runtimeRoot, "venv", "bin", "python"),
                Path.Combine(runtimeRoot, "venv", "bin", "python3"),
            };
        }

        public IReadOnlyList<string> GetFfmpegCandidates(string runtimeRoot) {
            if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                return new string[0];
            }
            var fileName = environment.Platform == ProductPlatformKind.Windows ? "ffmpeg.exe" : "ffmpeg";
            return new[] {
                Path.Combine(runtimeRoot, fileName),
                Path.Combine(runtimeRoot, "runtime", fileName),
                Path.Combine(runtimeRoot, "runtime", "bin", fileName),
                Path.Combine(runtimeRoot, "ffmpeg", fileName),
                Path.Combine(runtimeRoot, "ffmpeg", "bin", fileName),
                Path.Combine(runtimeRoot, "bin", fileName),
            };
        }

        public IReadOnlyList<string> GetHubertCandidates(string runtimeRoot) {
            return GetRootedCandidates(
                runtimeRoot,
                "hubert_base.pt",
                Path.Combine("assets", "hubert_base.pt"),
                Path.Combine("models", "hubert_base.pt"),
                Path.Combine("runtime", "hubert_base.pt"),
                Path.Combine("runtime", "assets", "hubert_base.pt"),
                Path.Combine("runtime", "models", "hubert_base.pt"));
        }

        public IReadOnlyList<string> GetRmvpeCandidates(string runtimeRoot) {
            return GetRootedCandidates(
                runtimeRoot,
                "rmvpe.pt",
                Path.Combine("assets", "rmvpe.pt"),
                Path.Combine("models", "rmvpe.pt"),
                Path.Combine("runtime", "rmvpe.pt"),
                Path.Combine("runtime", "assets", "rmvpe.pt"),
                Path.Combine("runtime", "models", "rmvpe.pt"));
        }

        public IReadOnlyList<string> GetWeightRootCandidates(string runtimeRoot) {
            return GetRootedCandidates(
                runtimeRoot,
                "weights",
                Path.Combine("models", "weights"),
                Path.Combine("runtime", "weights"),
                Path.Combine("runtime", "models", "weights"));
        }

        public IReadOnlyList<string> GetIndexRootCandidates(string runtimeRoot) {
            return GetRootedCandidates(
                runtimeRoot,
                "logs",
                Path.Combine("models", "logs"),
                Path.Combine("runtime", "logs"),
                Path.Combine("runtime", "models", "logs"));
        }

        public IReadOnlyList<string> GetLogRootCandidates(string runtimeRoot) {
            return GetIndexRootCandidates(runtimeRoot);
        }

        public IReadOnlyList<string> GetConfigRootCandidates(string runtimeRoot) {
            return GetRootedCandidates(runtimeRoot, "configs", Path.Combine("runtime", "configs"));
        }

        public IReadOnlyList<string> GetMuteRootCandidates(string runtimeRoot) {
            return GetRootedCandidates(
                runtimeRoot,
                Path.Combine("logs", "mute"),
                Path.Combine("models", "logs", "mute"),
                Path.Combine("runtime", "logs", "mute"),
                Path.Combine("runtime", "models", "logs", "mute"));
        }

        public IReadOnlyList<string> GetScriptCandidates(string runtimeRoot, string scriptName) {
            return GetRootedCandidates(
                runtimeRoot,
                scriptName,
                Path.Combine("tools", scriptName),
                Path.Combine("train", scriptName),
                Path.Combine("runtime", scriptName),
                Path.Combine("runtime", "tools", scriptName),
                Path.Combine("runtime", "train", scriptName));
        }

        static IReadOnlyList<string> GetRootedCandidates(string runtimeRoot, params string[] relativePaths) {
            if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                return new string[0];
            }
            var candidates = new List<string>(relativePaths.Length);
            foreach (var relativePath in relativePaths) {
                candidates.Add(Path.Combine(runtimeRoot, relativePath));
            }
            return candidates;
        }
    }
}
