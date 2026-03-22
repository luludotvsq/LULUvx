using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OpenUtau.Core.Rvc;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.SingerSetup {
    public sealed class PersonalSingerPackageBuildRequest {
        public string? SessionId { get; init; }
        public string SingerName { get; init; } = "My Singer";
        public string ModelPath { get; init; } = string.Empty;
        public string? SourceSingerRoot { get; init; }
        public string? PortraitPath { get; init; }
        public bool RegisterSinger { get; init; } = true;
    }

    public sealed class PersonalSingerPackageBuildResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public IReadOnlyList<RvcBatchConversionItem> ConvertedItems { get; init; } = Array.Empty<RvcBatchConversionItem>();
        public string PackagePath { get; init; } = string.Empty;
        public string InstalledSingerPath { get; init; } = string.Empty;
        public string ManifestPath { get; init; } = string.Empty;
        public string ReportPath { get; init; } = string.Empty;
    }

    public interface IPersonalSingerPackageBuildService {
        Task<PersonalSingerPackageBuildResult> RunAsync(
            PersonalSingerPackageBuildRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null);
    }

    public sealed class PersonalSingerPackageBuildService : IPersonalSingerPackageBuildService {
        readonly SingerSetupSessionStore sessionStore;
        readonly LuluSourceAssetCatalog assetCatalog;
        readonly SingerPackageBuilder packageBuilder;
        readonly SingerPackageInstaller packageInstaller;
        readonly RvcBatchConverter batchConverter;
        readonly IRvcRuntimeResolver runtimeResolver;
        readonly ISingerSetupPaths setupPaths;

        public PersonalSingerPackageBuildService(
            SingerSetupSessionStore? sessionStore = null,
            LuluSourceAssetCatalog? assetCatalog = null,
            SingerPackageBuilder? packageBuilder = null,
            SingerPackageInstaller? packageInstaller = null,
            RvcBatchConverter? batchConverter = null,
            IRvcRuntimeResolver? runtimeResolver = null,
            ISingerSetupPaths? setupPaths = null) {
            this.setupPaths = setupPaths ?? new SingerSetupPaths();
            this.sessionStore = sessionStore ?? new SingerSetupSessionStore();
            this.assetCatalog = assetCatalog ?? new LuluSourceAssetCatalog(this.setupPaths);
            this.packageBuilder = packageBuilder ?? new SingerPackageBuilder();
            this.packageInstaller = packageInstaller ?? new SingerPackageInstaller(this.setupPaths);
            this.batchConverter = batchConverter ?? new RvcBatchConverter();
            this.runtimeResolver = runtimeResolver ?? RvcRuntimeLocator.Resolver;
        }

        public async Task<PersonalSingerPackageBuildResult> RunAsync(
            PersonalSingerPackageBuildRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            if (string.IsNullOrWhiteSpace(request.SingerName)) {
                throw new ArgumentException("A singer name is required.", nameof(request));
            }

            var session = LoadOrCreateSession(request.SessionId);
            var resolvedModelPath = runtimeResolver.ResolveModelPath(request.ModelPath) ?? request.ModelPath;
            if (!File.Exists(resolvedModelPath)) {
                throw new FileNotFoundException("The trained model used for singer packaging was not found.", resolvedModelPath);
            }

            var sourceSingerRoot = string.IsNullOrWhiteSpace(request.SourceSingerRoot)
                ? setupPaths.GetBundledSingerPath(ProductDefaults.DefaultSingerId)
                : request.SourceSingerRoot!;
            if (!Directory.Exists(sourceSingerRoot)) {
                throw new DirectoryNotFoundException($"The source singer root was not found: {sourceSingerRoot}");
            }

            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.TrainedModelPath = resolvedModelPath;
            session.OnboardingStage = SingerSetupOnboardingStageNames.Stage2InProgress;
            session.LastError = string.Empty;
            sessionStore.Save(session);

            var packageRoot = EnsurePackagePath(session, request.SingerName);
            var manifestPath = Path.Combine(session.WorkingDirectory, "full-singer-manifest.json");
            var reportPath = Path.Combine(session.WorkingDirectory, "full-singer-report.json");

            try {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.PackageBaseCopied,
                    Message = "Preparing your singer package from the built-in LULU layout.",
                });
                if (!session.HasCheckpoint(SingerSetupCheckpointNames.PackageBaseCopied)) {
                    packageBuilder.CreatePackageSkeleton(new SingerPackageBuildRequest {
                        SourceSingerRoot = sourceSingerRoot,
                        TargetPackageRoot = packageRoot,
                        SingerName = request.SingerName,
                        PortraitPath = request.PortraitPath,
                    });
                    session.SingerPackagePath = packageRoot;
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.PackageBaseCopied,
                        new Dictionary<string, string> {
                            ["package_path"] = packageRoot,
                        });
                    sessionStore.Save(session);
                } else {
                    packageBuilder.RefreshPackageMetadata(new SingerPackageBuildRequest {
                        SourceSingerRoot = sourceSingerRoot,
                        TargetPackageRoot = packageRoot,
                        SingerName = request.SingerName,
                        PortraitPath = request.PortraitPath,
                    });
                }

                var sourceSamples = assetCatalog.EnumerateAllSamples(sourceSingerRoot);
                if (sourceSamples.Count == 0) {
                    throw new InvalidOperationException("No built-in voice assets were found for the full singer build.");
                }

                var items = LoadOrCreateItems(
                    session,
                    manifestPath,
                    Path.Combine(session.WorkingDirectory, "representative-subset-manifest.json"),
                    sourceSingerRoot,
                    packageRoot,
                    sourceSamples);

                if (!session.HasCheckpoint(SingerSetupCheckpointNames.FullConversionManifestCreated) || !File.Exists(manifestPath)) {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.FullConversionManifestCreated,
                        Message = "Planning the full singer conversion so setup can resume later if needed.",
                    });
                    File.WriteAllText(manifestPath, JsonConvert.SerializeObject(items, Formatting.Indented));
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.FullConversionManifestCreated,
                        new Dictionary<string, string> {
                            ["manifest_path"] = manifestPath,
                            ["sample_count"] = items.Length.ToString(),
                        });
                    sessionStore.Save(session);
                }

                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.FullSingerConverted,
                    Message = "Building the full version of your singer. Timing depends on your computer.",
                    CompletedUnits = items.Count(item =>
                        string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase)),
                    FailedUnits = items.Count(item =>
                        string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase)),
                    TotalUnits = items.Length,
                    CurrentItemLabel = items.FirstOrDefault(item =>
                        !string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.Status, "skipped", StringComparison.OrdinalIgnoreCase))
                    ?.RelativePath ?? string.Empty,
                });
                var conversionResult = await batchConverter.ConvertAsync(new RvcBatchConversionRequest {
                    ModelPath = resolvedModelPath,
                    ManifestPath = manifestPath,
                    WorkingDirectory = Path.Combine(session.WorkingDirectory, "full-singer-conversion"),
                    Items = items,
                    SkipCompleted = true,
                }, cancellationToken, new Progress<RvcBatchConversionProgress>(update => {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.FullSingerConverted,
                        Message = "Building the full version of your singer. Timing depends on your computer.",
                        CompletedUnits = update.CompletedCount,
                        FailedUnits = update.FailedCount,
                        TotalUnits = update.TotalCount,
                        CurrentItemLabel = update.CurrentItemLabel,
                    });
                }));
                packageBuilder.DeleteSourceFrqCompanions(conversionResult.Items
                    .Where(item => string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase))
                    .Select(item => item.TargetWav));

                if (conversionResult.FailedCount > 0) {
                    throw new InvalidOperationException(
                        $"Full singer packaging failed for {conversionResult.FailedCount} files. See {manifestPath}.");
                }

                session.MarkCheckpoint(
                    SingerSetupCheckpointNames.FullSingerConverted,
                    new Dictionary<string, string> {
                        ["completed"] = conversionResult.CompletedCount.ToString(),
                        ["manifest_path"] = manifestPath,
                        ["sample_count"] = conversionResult.Items.Count.ToString(),
                    });
                sessionStore.Save(session);

                var installedSingerPath = ResolveInstalledSingerPath(session);
                if (request.RegisterSinger) {
                    if (string.IsNullOrWhiteSpace(session.RegisteredSingerId)) {
                        session.RegisteredSingerId = packageInstaller.ResolveInstallDirectoryName(request.SingerName);
                    }
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.SingerRegistered,
                        Message = "Installing your personal singer inside LULUvx.",
                    });
                    installedSingerPath = packageInstaller.Install(packageRoot, session.RegisteredSingerId);
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.SingerRegistered,
                        new Dictionary<string, string> {
                            ["installed_path"] = installedSingerPath,
                            ["registered_id"] = session.RegisteredSingerId,
                        });
                    sessionStore.Save(session);
                }

                if (session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered)) {
                    session.OnboardingStage = SingerSetupOnboardingStageNames.Completed;
                    sessionStore.Save(session);
                }

                var result = new PersonalSingerPackageBuildResult {
                    Session = session,
                    ConvertedItems = conversionResult.Items,
                    PackagePath = packageRoot,
                    InstalledSingerPath = installedSingerPath,
                    ManifestPath = manifestPath,
                    ReportPath = reportPath,
                };
                File.WriteAllText(reportPath, JsonConvert.SerializeObject(result, Formatting.Indented));
                return result;
            } catch (OperationCanceledException) {
                session.LastError = string.Empty;
                sessionStore.Save(session);
                throw;
            } catch (FileNotFoundException e) when (!string.IsNullOrWhiteSpace(request.PortraitPath) &&
                string.Equals(e.FileName, request.PortraitPath, StringComparison.OrdinalIgnoreCase)) {
                throw SaveAndWrapPortraitFailure(session, e.FileName ?? request.PortraitPath!, e);
            } catch (Exception e) {
                session.LastError = e.Message;
                sessionStore.Save(session);
                throw;
            }
        }

        SingerSetupSession LoadOrCreateSession(string? sessionId) {
            if (!string.IsNullOrWhiteSpace(sessionId)) {
                var existing = sessionStore.TryLoad(sessionId);
                if (existing != null) {
                    return existing;
                }
            }
            return sessionStore.CreateSession();
        }

        static string EnsurePackagePath(SingerSetupSession session, string singerName) {
            if (!string.IsNullOrWhiteSpace(session.SingerPackagePath)) {
                return session.SingerPackagePath;
            }
            var sanitized = string.Concat(singerName.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch))).Trim();
            if (string.IsNullOrWhiteSpace(sanitized)) {
                sanitized = $"Singer-{session.SessionId[..8]}";
            }
            var packagePath = Path.Combine(session.WorkingDirectory, "Package", sanitized);
            session.SingerPackagePath = packagePath;
            return packagePath;
        }

        static RvcBatchConversionItem[] LoadOrCreateItems(
            SingerSetupSession session,
            string manifestPath,
            string seedManifestPath,
            string sourceSingerRoot,
            string packageRoot,
            IReadOnlyList<string> sourceSamples) {
            if (session.HasCheckpoint(SingerSetupCheckpointNames.FullConversionManifestCreated) && File.Exists(manifestPath)) {
                var saved = JsonConvert.DeserializeObject<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath));
                if (saved?.Length > 0) {
                    return saved;
                }
            }

            var seededStatuses = new Dictionary<string, RvcBatchConversionItem>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(seedManifestPath)) {
                var seededItems = JsonConvert.DeserializeObject<RvcBatchConversionItem[]>(File.ReadAllText(seedManifestPath))
                    ?? Array.Empty<RvcBatchConversionItem>();
                foreach (var item in seededItems) {
                    if (!string.IsNullOrWhiteSpace(item.RelativePath)) {
                        seededStatuses[item.RelativePath] = item;
                    }
                }
            }

            return sourceSamples.Select(sourcePath => {
                var relativePath = Path.GetRelativePath(sourceSingerRoot, sourcePath);
                if (seededStatuses.TryGetValue(relativePath, out var seeded)) {
                    return new RvcBatchConversionItem {
                        RelativePath = relativePath,
                        SourceWav = sourcePath,
                        TargetWav = Path.Combine(packageRoot, relativePath),
                        Status = seeded.Status,
                        Error = seeded.Error,
                        SampleRateIn = seeded.SampleRateIn,
                        SampleRateOut = seeded.SampleRateOut,
                        DurationInMs = seeded.DurationInMs,
                        DurationOutMs = seeded.DurationOutMs,
                    };
                }
                return new RvcBatchConversionItem {
                    RelativePath = relativePath,
                    SourceWav = sourcePath,
                    TargetWav = Path.Combine(packageRoot, relativePath),
                    Status = "pending",
                };
            }).ToArray();
        }

        internal static string ResolveInstalledSingerPathForTests(SingerSetupSession session) {
            return session.CompletedCheckpoints
                .FirstOrDefault(checkpoint =>
                    string.Equals(checkpoint.Name, SingerSetupCheckpointNames.SingerRegistered, StringComparison.OrdinalIgnoreCase))
                ?.Metadata.TryGetValue("installed_path", out var installedPath) == true
                    ? installedPath
                    : string.Empty;
        }

        static string ResolveInstalledSingerPath(SingerSetupSession session) {
            return ResolveInstalledSingerPathForTests(session);
        }

        SingerSetupUserFacingException SaveAndWrapPortraitFailure(
            SingerSetupSession session,
            string portraitPath,
            Exception innerException) {
            session.LastError = $"The uploaded portrait was not found at build time: {portraitPath}";
            sessionStore.Save(session);
            return new SingerSetupUserFacingException(
                "I couldn't find your portrait for Stage 2",
                "Your voice model and setup progress are still saved. Please reselect your portrait and try Stage 2 again.",
                session.LastError,
                innerException);
        }
    }
}
