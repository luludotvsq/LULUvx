using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OpenUtau.Core.Platform;

namespace OpenUtau.Core.Rvc {
    public sealed class RvcTrainingBackendAvailability {
        [JsonProperty("cuda")]
        public bool HasCuda { get; init; }

        [JsonProperty("cuda_count")]
        public int CudaDeviceCount { get; init; }

        [JsonProperty("mps")]
        public bool HasMps { get; init; }

        [JsonIgnore]
        public bool CanTrain => HasCuda || HasMps;

        [JsonIgnore]
        public string Summary => HasCuda
            ? $"CUDA ready ({CudaDeviceCount} device(s))"
            : HasMps
                ? "Metal ready"
                : "No supported training GPU backend detected";
    }

    public interface IRvcTrainingBackendProbe {
        Task<RvcTrainingBackendAvailability> ProbeAsync(
            RvcTrainingRuntimeInfo runtime,
            CancellationToken cancellationToken = default);
    }

    public sealed class RvcTrainingBackendProbe : IRvcTrainingBackendProbe {
        readonly IExternalProcessRunner processRunner;

        public RvcTrainingBackendProbe(IExternalProcessRunner? processRunner = null) {
            this.processRunner = processRunner ?? new SystemExternalProcessRunner();
        }

        public async Task<RvcTrainingBackendAvailability> ProbeAsync(
            RvcTrainingRuntimeInfo runtime,
            CancellationToken cancellationToken = default) {
            if (runtime == null) {
                throw new ArgumentNullException(nameof(runtime));
            }

            var probeScript =
                "import json, torch; " +
                "mps = bool(hasattr(torch, 'backends') and hasattr(torch.backends, 'mps') and torch.backends.mps.is_available()); " +
                "cuda = bool(torch.cuda.is_available()); " +
                "count = int(torch.cuda.device_count() if cuda else 0); " +
                "print(json.dumps({'cuda': cuda, 'cuda_count': count, 'mps': mps}))";
            var result = await processRunner.RunAsync(new ProcessExecutionRequest {
                FileName = runtime.PythonExePath,
                WorkingDirectory = runtime.VendorSource,
                Arguments = new[] { "-c", probeScript },
                CaptureOutput = true,
                Timeout = TimeSpan.FromSeconds(20),
            }, cancellationToken);
            if (result.TimedOut) {
                throw new TimeoutException("Timed out while checking the local voice training runtime.");
            }
            if (result.ExitCode != 0) {
                throw new InvalidOperationException(
                    $"Voice training runtime check failed: {FirstUsefulLine(result.StandardError, result.StandardOutput)}");
            }

            var payload = result.StandardOutput
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .LastOrDefault(line => line.StartsWith("{", StringComparison.Ordinal));
            if (string.IsNullOrWhiteSpace(payload)) {
                throw new InvalidOperationException("Voice training runtime check did not return a readable backend result.");
            }
            return JsonConvert.DeserializeObject<RvcTrainingBackendAvailability>(payload)
                ?? throw new InvalidOperationException("Voice training runtime check returned invalid backend data.");
        }

        static string FirstUsefulLine(params string[] values) {
            foreach (var value in values.Where(value => !string.IsNullOrWhiteSpace(value))) {
                var line = value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => part.Trim())
                    .FirstOrDefault(part => !string.IsNullOrWhiteSpace(part));
                if (!string.IsNullOrWhiteSpace(line)) {
                    return line;
                }
            }
            return "Unknown runtime error.";
        }
    }
}
