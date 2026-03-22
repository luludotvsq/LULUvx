using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUtau.Core.Platform {
    public sealed class ProcessExecutionRequest {
        public string FileName { get; init; } = string.Empty;
        public string WorkingDirectory { get; init; } = string.Empty;
        public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();
        public IReadOnlyDictionary<string, string?> EnvironmentVariables { get; init; } =
            new Dictionary<string, string?>();
        public bool CaptureOutput { get; init; } = true;
        public TimeSpan? Timeout { get; init; }
    }

    public sealed class ProcessExecutionResult {
        public int ExitCode { get; init; }
        public bool TimedOut { get; init; }
        public string StandardOutput { get; init; } = string.Empty;
        public string StandardError { get; init; } = string.Empty;
    }

    public interface IExternalProcessRunner {
        Task<ProcessExecutionResult> RunAsync(
            ProcessExecutionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class SystemExternalProcessRunner : IExternalProcessRunner {
        public async Task<ProcessExecutionResult> RunAsync(
            ProcessExecutionRequest request,
            CancellationToken cancellationToken = default) {
            if (string.IsNullOrWhiteSpace(request.FileName)) {
                throw new ArgumentException("Process file name must be provided.", nameof(request));
            }
            using var process = new Process();
            var startInfo = new ProcessStartInfo(request.FileName) {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = request.CaptureOutput,
                RedirectStandardError = request.CaptureOutput,
            };
            if (!string.IsNullOrWhiteSpace(request.WorkingDirectory)) {
                startInfo.WorkingDirectory = request.WorkingDirectory;
            }
            foreach (var argument in request.Arguments) {
                startInfo.ArgumentList.Add(argument);
            }
            foreach (var pair in request.EnvironmentVariables) {
                if (pair.Value == null) {
                    startInfo.Environment.Remove(pair.Key);
                } else {
                    startInfo.Environment[pair.Key] = pair.Value;
                }
            }
            process.StartInfo = startInfo;

            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            Task<string>? stdoutTask = null;
            Task<string>? stderrTask = null;

            if (!process.Start()) {
                throw new InvalidOperationException($"Failed to start process {request.FileName}.");
            }
            if (request.CaptureOutput) {
                stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            }

            using var timeoutCts = request.Timeout.HasValue && request.Timeout.Value > TimeSpan.Zero
                ? new CancellationTokenSource(request.Timeout.Value)
                : null;
            using var linkedCts = timeoutCts == null
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            bool timedOut = false;
            try {
                await process.WaitForExitAsync(linkedCts.Token);
            } catch (OperationCanceledException) when (timeoutCts?.IsCancellationRequested == true) {
                timedOut = true;
                TryKill(process);
            } catch (OperationCanceledException) {
                TryKill(process);
                throw;
            }

            if (stdoutTask != null) {
                stdout.Append(await stdoutTask);
            }
            if (stderrTask != null) {
                stderr.Append(await stderrTask);
            }

            return new ProcessExecutionResult {
                ExitCode = process.HasExited ? process.ExitCode : -1,
                TimedOut = timedOut,
                StandardOutput = stdout.ToString(),
                StandardError = stderr.ToString(),
            };
        }

        static void TryKill(Process process) {
            try {
                if (!process.HasExited) {
                    process.Kill(entireProcessTree: true);
                }
            } catch {
            }
        }
    }
}
