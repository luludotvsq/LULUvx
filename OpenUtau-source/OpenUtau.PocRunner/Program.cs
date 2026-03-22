using System.Text;
using Newtonsoft.Json;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Util;

namespace LULUvx.PocRunner {
    internal static class Program {
        static async Task<int> Main(string[] args) {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            var options = ParseArgs(args);
            if (!options.TryGetValue("model", out var modelPath) || string.IsNullOrWhiteSpace(modelPath)) {
                Console.Error.WriteLine("Missing required argument: --model <path-to-trained-model>");
                return 1;
            }
            if (!options.TryGetValue("source-singer", out var sourceSingerRoot) || string.IsNullOrWhiteSpace(sourceSingerRoot)) {
                Console.Error.WriteLine("Missing required argument: --source-singer <path-to-lulu-singer-root>");
                return 1;
            }

            var singerName = options.TryGetValue("name", out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : "POC Singer";
            var outputRoot = options.TryGetValue("output-root", out var output)
                && !string.IsNullOrWhiteSpace(output)
                ? Path.GetFullPath(output)
                : Path.Combine(Environment.CurrentDirectory, "poc-output");
            var installRoot = options.TryGetValue("install-root", out var install)
                && !string.IsNullOrWhiteSpace(install)
                ? Path.GetFullPath(install)
                : Path.Combine(outputRoot, "Singers");
            var sessionRoot = Path.Combine(outputRoot, "Sessions");
            Directory.CreateDirectory(outputRoot);
            Directory.CreateDirectory(installRoot);
            Directory.CreateDirectory(sessionRoot);

            if (options.TryGetValue("rvc-root", out var rvcRoot) && !string.IsNullOrWhiteSpace(rvcRoot)) {
                Environment.SetEnvironmentVariable("LULUVX_RVC_ROOT", Path.GetFullPath(rvcRoot));
            }

            Preferences.Default.AdditionalSingerPath = installRoot;
            Preferences.Default.InstallToAdditionalSingersPath = true;
            Preferences.Save();

            var sessionStore = new SingerSetupSessionStore(sessionRoot);
            var service = new PersonalSingerProofOfConcept(sessionStore: sessionStore);
            var result = await service.RunAsync(new PersonalSingerProofOfConceptRequest {
                SessionId = options.TryGetValue("session", out var sessionId) ? sessionId : null,
                SingerName = singerName,
                ModelPath = Path.GetFullPath(modelPath),
                SourceSingerRoot = Path.GetFullPath(sourceSingerRoot),
                PortraitPath = options.TryGetValue("portrait", out var portrait) ? Path.GetFullPath(portrait) : null,
                RegisterSinger = !options.ContainsKey("no-register"),
                TotalSampleLimit = options.TryGetValue("sample-limit", out var sampleLimitText) && int.TryParse(sampleLimitText, out var sampleLimit)
                    ? sampleLimit
                    : 24,
            });

            var resultPath = Path.Combine(outputRoot, "last-run.json");
            File.WriteAllText(resultPath, JsonConvert.SerializeObject(result, Formatting.Indented));
            Console.WriteLine(JsonConvert.SerializeObject(new {
                session = result.Session.SessionId,
                manifest = result.ManifestPath,
                package = result.PackagePath,
                installedSinger = result.InstalledSingerPath,
                report = result.ReportPath,
                result = resultPath,
            }, Formatting.Indented));
            return 0;
        }

        static Dictionary<string, string> ParseArgs(IReadOnlyList<string> args) {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < args.Count; i++) {
                var arg = args[i];
                if (!arg.StartsWith("--", StringComparison.Ordinal)) {
                    continue;
                }
                var key = arg[2..];
                if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) {
                    result[key] = args[++i];
                } else {
                    result[key] = "true";
                }
            }
            return result;
        }
    }
}
