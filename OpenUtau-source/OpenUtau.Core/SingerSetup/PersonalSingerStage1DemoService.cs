using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OpenUtau.Core.Rvc;

namespace OpenUtau.Core.SingerSetup {
    public sealed class PersonalSingerStage1DemoRequest {
        public string SessionId { get; init; } = string.Empty;
        public string ModelPath { get; init; } = string.Empty;
        public string AcapellaPath { get; init; } = string.Empty;
        public string InstrumentalPath { get; init; } = string.Empty;
    }

    public sealed class PersonalSingerStage1DemoResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public string DemoVocalPath { get; init; } = string.Empty;
        public string DemoMixPath { get; init; } = string.Empty;
        public string ManifestPath { get; init; } = string.Empty;
    }

    public interface IPersonalSingerStage1DemoService {
        Task<PersonalSingerStage1DemoResult> RunAsync(
            PersonalSingerStage1DemoRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null);
    }

    public sealed class PersonalSingerStage1DemoService : IPersonalSingerStage1DemoService {
        readonly SingerSetupSessionStore sessionStore;
        readonly RvcBatchConverter batchConverter;

        public PersonalSingerStage1DemoService(
            SingerSetupSessionStore? sessionStore = null,
            RvcBatchConverter? batchConverter = null) {
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.batchConverter = batchConverter ?? new RvcBatchConverter();
        }

        public async Task<PersonalSingerStage1DemoResult> RunAsync(
            PersonalSingerStage1DemoRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            if (string.IsNullOrWhiteSpace(request.SessionId)) {
                throw new ArgumentException("A singer setup session is required.", nameof(request));
            }
            if (string.IsNullOrWhiteSpace(request.ModelPath) || !File.Exists(request.ModelPath)) {
                throw new FileNotFoundException("The trained voice model for Stage 1 was not found.", request.ModelPath);
            }
            if (string.IsNullOrWhiteSpace(request.AcapellaPath) || !File.Exists(request.AcapellaPath)) {
                throw new FileNotFoundException("The Starstruck acapella source was not found.", request.AcapellaPath);
            }
            if (string.IsNullOrWhiteSpace(request.InstrumentalPath) || !File.Exists(request.InstrumentalPath)) {
                throw new FileNotFoundException("The Starstruck instrumental source was not found.", request.InstrumentalPath);
            }

            var session = sessionStore.TryLoad(request.SessionId)
                ?? throw new InvalidOperationException("There is no saved singer setup session to finish Stage 1.");
            var demoRoot = Path.Combine(session.WorkingDirectory, "Stage1Demo");
            Directory.CreateDirectory(demoRoot);

            var demoVocalPath = string.IsNullOrWhiteSpace(session.GeneratedDemoVocalPath)
                ? Path.Combine(demoRoot, "Starstruck demo vocal.wav")
                : session.GeneratedDemoVocalPath;
            var demoMixPath = string.IsNullOrWhiteSpace(session.GeneratedDemoMixPath)
                ? Path.Combine(demoRoot, "Starstruck demo.wav")
                : session.GeneratedDemoMixPath;
            var manifestPath = Path.Combine(demoRoot, "stage1-demo-manifest.json");

            try {
                if (!session.HasCheckpoint(SingerSetupCheckpointNames.DemoVocalConverted) ||
                    !File.Exists(demoVocalPath)) {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.DemoVocalConverted,
                        Message = "Trying your new voice on the Starstruck vocal.",
                    });
                    var conversionItems = LoadOrCreateItems(manifestPath, request.AcapellaPath, demoVocalPath);
                    var conversionResult = await batchConverter.ConvertAsync(new RvcBatchConversionRequest {
                        ModelPath = request.ModelPath,
                        ManifestPath = manifestPath,
                        WorkingDirectory = Path.Combine(demoRoot, "conversion"),
                        Items = conversionItems,
                        SkipCompleted = true,
                    }, cancellationToken);
                    if (conversionResult.FailedCount > 0) {
                        throw new InvalidOperationException(
                            $"The Stage 1 Starstruck vocal conversion failed. See {manifestPath}.");
                    }
                    session.GeneratedDemoVocalPath = demoVocalPath;
                    session.LastError = string.Empty;
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.DemoVocalConverted,
                        new Dictionary<string, string> {
                            ["demo_vocal_path"] = demoVocalPath,
                            ["manifest_path"] = manifestPath,
                            ["source_path"] = request.AcapellaPath,
                        });
                    sessionStore.Save(session);
                } else {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.DemoVocalConverted,
                        Message = "Reusing the Starstruck vocal I already converted for this session.",
                    });
                }

                if (!session.HasCheckpoint(SingerSetupCheckpointNames.DemoMixCreated) ||
                    !File.Exists(demoMixPath)) {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.DemoMixCreated,
                        Message = "Mixing your Starstruck cover so it is ready to play.",
                    });
                    Stage1DemoAudioMixer.CreateReferenceMatchedMix(
                        request.AcapellaPath,
                        request.InstrumentalPath,
                        demoVocalPath,
                        demoMixPath);
                    session.GeneratedDemoMixPath = demoMixPath;
                    session.LastError = string.Empty;
                    session.OnboardingStage = SingerSetupOnboardingStageNames.Stage1Reveal;
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.DemoMixCreated,
                        new Dictionary<string, string> {
                            ["demo_mix_path"] = demoMixPath,
                            ["demo_vocal_path"] = demoVocalPath,
                            ["instrumental_path"] = request.InstrumentalPath,
                        });
                    sessionStore.Save(session);
                } else {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.DemoMixCreated,
                        Message = "Reusing the Starstruck demo mix I already prepared for this session.",
                    });
                }

                return new PersonalSingerStage1DemoResult {
                    Session = session,
                    DemoVocalPath = demoVocalPath,
                    DemoMixPath = demoMixPath,
                    ManifestPath = manifestPath,
                };
            } catch (OperationCanceledException) {
                session.LastError = string.Empty;
                sessionStore.Save(session);
                throw;
            } catch (Exception ex) {
                session.LastError = ex.Message;
                sessionStore.Save(session);
                throw;
            }
        }

        static RvcBatchConversionItem[] LoadOrCreateItems(
            string manifestPath,
            string sourcePath,
            string targetPath) {
            if (File.Exists(manifestPath)) {
                var saved = JsonConvert.DeserializeObject<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath));
                if (saved?.Length > 0) {
                    return saved;
                }
            }
            return new[] {
                new RvcBatchConversionItem {
                    RelativePath = Path.GetFileName(targetPath),
                    SourceWav = sourcePath,
                    TargetWav = targetPath,
                    Status = "pending",
                },
            };
        }
    }
}
