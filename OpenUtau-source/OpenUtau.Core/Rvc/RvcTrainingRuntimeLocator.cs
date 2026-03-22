using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Core.Platform;

namespace OpenUtau.Core.Rvc {
    public sealed class RvcTrainingRuntimeInfo {
        public string VendorSource { get; init; } = string.Empty;
        public string PythonExePath { get; init; } = string.Empty;
        public string FfmpegPath { get; init; } = string.Empty;
        public string ConfigRoot { get; init; } = string.Empty;
        public string HubertPath { get; init; } = string.Empty;
        public string RmvpePath { get; init; } = string.Empty;
        public string WeightRoot { get; init; } = string.Empty;
        public string LogRoot { get; init; } = string.Empty;
        public string MuteRoot { get; init; } = string.Empty;
        public string PreprocessScriptPath { get; init; } = string.Empty;
        public string ExtractF0ScriptPath { get; init; } = string.Empty;
        public string ExtractFeatureScriptPath { get; init; } = string.Empty;
        public string TrainScriptPath { get; init; } = string.Empty;
        public IReadOnlyList<GpuBackendInfo> SupportedBackends { get; init; } = Array.Empty<GpuBackendInfo>();
    }

    public interface IRvcTrainingRuntimeResolver {
        RvcTrainingRuntimeInfo ResolveRuntime();
        IReadOnlyList<string> GetRootCandidates();
    }

    public sealed class RvcTrainingRuntimeResolver : IRvcTrainingRuntimeResolver {
        readonly IProductEnvironment environment;
        readonly IFfmpegLocator ffmpegLocator;
        readonly IGpuBackendDetector gpuBackendDetector;
        readonly IRvcRuntimeResolver runtimeResolver;
        readonly IRvcRuntimeLayout runtimeLayout;

        public RvcTrainingRuntimeResolver(
            IProductEnvironment? environment = null,
            IFfmpegLocator? ffmpegLocator = null,
            IGpuBackendDetector? gpuBackendDetector = null,
            IRvcRuntimeResolver? runtimeResolver = null,
            IRvcRuntimeLayout? runtimeLayout = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.ffmpegLocator = ffmpegLocator ?? new FfmpegLocator(this.environment);
            this.gpuBackendDetector = gpuBackendDetector ?? new DefaultGpuBackendDetector(this.environment);
            this.runtimeResolver = runtimeResolver ?? new RvcRuntimeResolver(this.environment);
            this.runtimeLayout = runtimeLayout ?? new RvcRuntimeLayout(this.environment);
        }

        public RvcTrainingRuntimeInfo ResolveRuntime() {
            var vendorSource = GetRootCandidates().FirstOrDefault(Directory.Exists);
            if (string.IsNullOrWhiteSpace(vendorSource)) {
                throw new DirectoryNotFoundException(
                    "RVC training runtime root was not found. Install the bundled runtime or set LULUVX_RVC_ROOT.");
            }
            RvcRuntimeCompatibility.NormalizeRuntime(vendorSource);
            ResolveExistingDirectory(GetI18nRootCandidates(vendorSource), required: true);

            var ffmpegPath = ffmpegLocator.TryResolve();
            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath)) {
                throw new FileNotFoundException("ffmpeg was not found for the RVC training runtime.");
            }

            return new RvcTrainingRuntimeInfo {
                VendorSource = vendorSource,
                PythonExePath = ResolveExistingFile(GetPythonCandidates(vendorSource)),
                FfmpegPath = ffmpegPath,
                ConfigRoot = ResolveExistingDirectory(GetConfigRootCandidates(vendorSource), required: true),
                HubertPath = ResolveExistingFile(GetHubertCandidates(vendorSource)),
                RmvpePath = ResolveExistingFile(GetRmvpeCandidates(vendorSource)),
                WeightRoot = ResolveExistingDirectory(GetWeightRootCandidates(vendorSource), required: false),
                LogRoot = ResolveExistingDirectory(GetLogRootCandidates(vendorSource), required: false),
                MuteRoot = ResolveExistingDirectory(GetMuteRootCandidates(vendorSource), required: true),
                PreprocessScriptPath = ResolveExistingFile(GetScriptCandidates(vendorSource, "trainset_preprocess_pipeline_print.py")),
                ExtractF0ScriptPath = ResolveExistingFile(GetScriptCandidates(vendorSource, "extract_f0_print.py")),
                ExtractFeatureScriptPath = ResolveExistingFile(GetScriptCandidates(vendorSource, "extract_feature_print.py")),
                TrainScriptPath = ResolveExistingFile(GetScriptCandidates(vendorSource, "train_nsf_sim_cache_sid_load_pretrain.py")),
                SupportedBackends = gpuBackendDetector.GetBackends(),
            };
        }

        public IReadOnlyList<string> GetRootCandidates() {
            return runtimeResolver.GetRootCandidates();
        }

        IEnumerable<string?> GetPythonCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable("LULUVX_RVC_PYTHON");
            foreach (var candidate in runtimeLayout.GetPythonCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetHubertCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable("LULUVX_RVC_HUBERT");
            foreach (var candidate in runtimeLayout.GetHubertCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetRmvpeCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable("LULUVX_RVC_RMVPE");
            foreach (var candidate in runtimeLayout.GetRmvpeCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetWeightRootCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable("LULUVX_RVC_WEIGHT_ROOT");
            foreach (var candidate in runtimeLayout.GetWeightRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetLogRootCandidates(string runtimeRoot) {
            yield return Environment.GetEnvironmentVariable("LULUVX_RVC_INDEX_ROOT");
            foreach (var candidate in runtimeLayout.GetLogRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetConfigRootCandidates(string runtimeRoot) {
            foreach (var candidate in runtimeLayout.GetConfigRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetMuteRootCandidates(string runtimeRoot) {
            foreach (var candidate in runtimeLayout.GetMuteRootCandidates(runtimeRoot)) {
                yield return candidate;
            }
        }

        IEnumerable<string?> GetI18nRootCandidates(string runtimeRoot) {
            yield return Path.Combine(runtimeRoot, "i18n");
            yield return Path.Combine(runtimeRoot, "runtime", "i18n");
        }

        IEnumerable<string?> GetScriptCandidates(string runtimeRoot, string scriptName) {
            foreach (var candidate in runtimeLayout.GetScriptCandidates(runtimeRoot, scriptName)) {
                yield return candidate;
            }
        }

        static string ResolveExistingFile(IEnumerable<string?> candidates) {
            var file = candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .FirstOrDefault(File.Exists);
            if (file == null) {
                throw new FileNotFoundException("A required RVC training runtime file was not found.");
            }
            return file;
        }

        static string ResolveExistingDirectory(IEnumerable<string?> candidates, bool required) {
            var directory = candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!)
                .FirstOrDefault(Directory.Exists);
            if (directory == null && required) {
                throw new DirectoryNotFoundException("A required RVC training runtime directory was not found.");
            }
            return directory ?? string.Empty;
        }
    }
}
