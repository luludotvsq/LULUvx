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
    public sealed class PersonalSingerProofOfConceptRequest {
        public string? SessionId { get; init; }
        public string SingerName { get; init; } = "My Singer";
        public string ModelPath { get; init; } = string.Empty;
        public string? SourceSingerRoot { get; init; }
        public string? PortraitPath { get; init; }
        public bool RegisterSinger { get; init; } = true;
        public int MaxPerTopLevelDirectory { get; init; } = 2;
        public int TotalSampleLimit { get; init; } = 24;
    }

    public sealed class PersonalSingerProofOfConceptResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public IReadOnlyList<RvcBatchConversionItem> ConvertedItems { get; init; } = Array.Empty<RvcBatchConversionItem>();
        public string PackagePath { get; init; } = string.Empty;
        public string InstalledSingerPath { get; init; } = string.Empty;
        public string ManifestPath { get; init; } = string.Empty;
        public string ReportPath { get; init; } = string.Empty;
    }

    public interface IPersonalSingerProofOfConceptService {
        Task<PersonalSingerProofOfConceptResult> RunAsync(
            PersonalSingerProofOfConceptRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null);
    }

    public sealed class PersonalSingerProofOfConcept : IPersonalSingerProofOfConceptService {
        readonly SingerSetupSessionStore sessionStore;
        readonly LuluSourceAssetCatalog assetCatalog;
        readonly SingerPackageBuilder packageBuilder;
        readonly SingerPackageInstaller packageInstaller;
        readonly RvcBatchConverter batchConverter;
        readonly IRvcRuntimeResolver runtimeResolver;
        readonly ISingerSetupPaths setupPaths;

        public PersonalSingerProofOfConcept(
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

        public async Task<PersonalSingerProofOfConceptResult> RunAsync(
            PersonalSingerProofOfConceptRequest request,
            CancellationToken cancellationToken = default,
            IProgress<SingerSetupProgressInfo>? progress = null) {
            if (string.IsNullOrWhiteSpace(request.SingerName)) {
                throw new ArgumentException("A singer name is required.", nameof(request));
            }
            var session = LoadOrCreateSession(request.SessionId);
            var resolvedModelPath = runtimeResolver.ResolveModelPath(request.ModelPath) ?? request.ModelPath;
            if (!File.Exists(resolvedModelPath)) {
                throw new FileNotFoundException("The trained model used for the proof of concept was not found.", resolvedModelPath);
            }

            var sourceSingerRoot = string.IsNullOrWhiteSpace(request.SourceSingerRoot)
                ? setupPaths.GetBundledSingerPath(ProductDefaults.DefaultSingerId)
                : request.SourceSingerRoot!;
            if (!Directory.Exists(sourceSingerRoot)) {
                throw new DirectoryNotFoundException($"The source singer root was not found: {sourceSingerRoot}");
            }

            session.Choice = SingerSetupChoice.BuildMyOwnSinger;
            session.TrainedModelPath = resolvedModelPath;
            session.LastError = string.Empty;
            sessionStore.Save(session);

            var packageRoot = EnsurePackagePath(session, request.SingerName);
            var manifestPath = Path.Combine(session.WorkingDirectory, "representative-subset-manifest.json");
            var reportPath = Path.Combine(session.WorkingDirectory, "representative-subset-report.json");

            try {
                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.PackageBaseCopied,
                    Message = "Preparing a sample singer package from the built-in LULU layout.",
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

                var representativeSubset = assetCatalog.EnumerateRepresentativeSubset(
                    sourceSingerRoot,
                    request.MaxPerTopLevelDirectory,
                    request.TotalSampleLimit);
                if (representativeSubset.Count == 0 && !File.Exists(manifestPath)) {
                    throw new InvalidOperationException("No built-in voice assets were found for the sample singer build.");
                }

                var items = LoadOrCreateItems(
                    session,
                    manifestPath,
                    sourceSingerRoot,
                    packageRoot,
                    representativeSubset);

                if (!session.HasCheckpoint(SingerSetupCheckpointNames.ConversionManifestCreated) || !File.Exists(manifestPath)) {
                    progress?.Report(new SingerSetupProgressInfo {
                        StageKey = SingerSetupCheckpointNames.ConversionManifestCreated,
                        Message = "Planning a representative sample build so setup can resume later if needed.",
                    });
                    File.WriteAllText(manifestPath, JsonConvert.SerializeObject(items, Formatting.Indented));
                    session.MarkCheckpoint(
                        SingerSetupCheckpointNames.ConversionManifestCreated,
                        new Dictionary<string, string> {
                            ["manifest_path"] = manifestPath,
                            ["sample_count"] = items.Length.ToString(),
                        });
                    sessionStore.Save(session);
                }

                progress?.Report(new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.RepresentativeSubsetConverted,
                    Message = "Building a representative sample singer so LULUvx can verify the result first.",
                });
                var conversionResult = await batchConverter.ConvertAsync(new RvcBatchConversionRequest {
                    ModelPath = resolvedModelPath,
                    ManifestPath = manifestPath,
                    WorkingDirectory = Path.Combine(session.WorkingDirectory, "representative-subset-conversion"),
                    Items = items,
                    SkipCompleted = true,
                }, cancellationToken);
                packageBuilder.DeleteSourceFrqCompanions(conversionResult.Items
                    .Where(item => string.Equals(item.Status, "completed", StringComparison.OrdinalIgnoreCase))
                    .Select(item => item.TargetWav));

                if (conversionResult.FailedCount > 0) {
                    throw new InvalidOperationException(
                        $"Representative subset conversion failed for {conversionResult.FailedCount} files. See {manifestPath}.");
                }

                session.MarkCheckpoint(
                    SingerSetupCheckpointNames.RepresentativeSubsetConverted,
                    new Dictionary<string, string> {
                        ["completed"] = conversionResult.CompletedCount.ToString(),
                        ["manifest_path"] = manifestPath,
                    });
                sessionStore.Save(session);

                var installedSingerPath = string.Empty;
                if (request.RegisterSinger) {
                    if (string.IsNullOrWhiteSpace(session.RegisteredSingerId)) {
                        session.RegisteredSingerId = packageInstaller.ResolveInstallDirectoryName(request.SingerName);
                    }
                    installedSingerPath = ResolveInstalledSingerPath(session);
                    if (string.IsNullOrWhiteSpace(installedSingerPath) || !Directory.Exists(installedSingerPath)) {
                        progress?.Report(new SingerSetupProgressInfo {
                            StageKey = SingerSetupCheckpointNames.SingerRegistered,
                            Message = "Installing the sample singer inside LULUvx.",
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
                }

                var result = new PersonalSingerProofOfConceptResult {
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

        static RvcBatchConversionItem CreateItem(string sourceSingerRoot, string packageRoot, string sourcePath) {
            var relativePath = Path.GetRelativePath(sourceSingerRoot, sourcePath);
            return new RvcBatchConversionItem {
                RelativePath = relativePath,
                SourceWav = sourcePath,
                TargetWav = Path.Combine(packageRoot, relativePath),
                Status = "pending",
            };
        }

        static RvcBatchConversionItem[] LoadOrCreateItems(
            SingerSetupSession session,
            string manifestPath,
            string sourceSingerRoot,
            string packageRoot,
            IReadOnlyList<string> representativeSubset) {
            if (session.HasCheckpoint(SingerSetupCheckpointNames.ConversionManifestCreated) && File.Exists(manifestPath)) {
                var saved = JsonConvert.DeserializeObject<RvcBatchConversionItem[]>(File.ReadAllText(manifestPath));
                if (saved?.Length > 0) {
                    return saved;
                }
            }
            return representativeSubset
                .Select(sourcePath => CreateItem(sourceSingerRoot, packageRoot, sourcePath))
                .ToArray();
        }

        static string ResolveInstalledSingerPath(SingerSetupSession session) {
            return session.CompletedCheckpoints
                .FirstOrDefault(checkpoint =>
                    string.Equals(checkpoint.Name, SingerSetupCheckpointNames.SingerRegistered, StringComparison.OrdinalIgnoreCase))
                ?.Metadata.TryGetValue("installed_path", out var installedPath) == true
                    ? installedPath
                    : string.Empty;
        }
    }
}
