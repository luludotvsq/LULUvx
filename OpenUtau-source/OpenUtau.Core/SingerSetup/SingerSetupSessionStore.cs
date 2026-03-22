using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupSessionStore {
        readonly string rootPath;
        readonly ISingerSetupPaths setupPaths;

        public SingerSetupSessionStore(string? rootPath = null, ISingerSetupPaths? setupPaths = null) {
            this.setupPaths = setupPaths ?? new SingerSetupPaths();
            this.rootPath = rootPath ?? this.setupPaths.SetupDataRoot;
            Directory.CreateDirectory(this.rootPath);
        }

        public string RootPath => rootPath;

        public SingerSetupSession CreateSession() {
            var session = new SingerSetupSession {
                WorkingDirectory = Path.Combine(rootPath, "sessions", Guid.NewGuid().ToString("N")),
            };
            Save(session);
            return session;
        }

        public void Save(SingerSetupSession session) {
            session.UpdatedAt = DateTimeOffset.UtcNow;
            Directory.CreateDirectory(rootPath);
            Directory.CreateDirectory(Path.Combine(rootPath, "sessions"));
            if (!string.IsNullOrWhiteSpace(session.WorkingDirectory)) {
                Directory.CreateDirectory(session.WorkingDirectory);
            }
            File.WriteAllText(
                GetSessionFilePath(session.SessionId),
                JsonConvert.SerializeObject(session, Formatting.Indented));
        }

        public SingerSetupSession? TryLoad(string sessionId) {
            var path = GetSessionFilePath(sessionId);
            if (!File.Exists(path)) {
                return null;
            }
            return JsonConvert.DeserializeObject<SingerSetupSession>(File.ReadAllText(path));
        }

        public IReadOnlyList<SingerSetupSession> LoadAll() {
            if (!Directory.Exists(rootPath)) {
                return Array.Empty<SingerSetupSession>();
            }
            return Directory.EnumerateFiles(rootPath, "*.json", SearchOption.TopDirectoryOnly)
                .Select(path => JsonConvert.DeserializeObject<SingerSetupSession>(File.ReadAllText(path)))
                .OfType<SingerSetupSession>()
                .OrderByDescending(session => session.UpdatedAt)
                .ToArray();
        }

        public string GetSessionFilePath(string sessionId) {
            return Path.Combine(rootPath, $"{sessionId}.json");
        }
    }
}
