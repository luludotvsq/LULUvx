using System;
using System.Collections.Generic;

namespace OpenUtau.Core.SingerSetup {
    public enum SingerSetupChoice {
        None,
        UseLuluNow,
        BuildMyOwnSinger,
    }

    public enum VoiceInputKind {
        Unknown,
        SingleFile,
        Folder,
        ZipArchive,
    }

    public sealed class SingerSetupCheckpoint {
        public string Name { get; set; } = string.Empty;
        public DateTimeOffset CompletedAt { get; set; }
        public Dictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
    }

    public sealed class SingerSetupSession {
        public string SessionId { get; set; } = Guid.NewGuid().ToString("N");
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
        public SingerSetupChoice Choice { get; set; }
        public string CurrentCheckpoint { get; set; } = string.Empty;
        public string OnboardingStage { get; set; } = string.Empty;
        public string SingerName { get; set; } = string.Empty;
        public VoiceInputKind VoiceInputKind { get; set; }
        public string OriginalSourcePath { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string OriginalPortraitPath { get; set; } = string.Empty;
        public string PortraitPath { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = string.Empty;
        public string PreparedDatasetPath { get; set; } = string.Empty;
        public string TrainingExperimentName { get; set; } = string.Empty;
        public string TrainingExperimentPath { get; set; } = string.Empty;
        public string TrainingPlanPath { get; set; } = string.Empty;
        public string TrainingConfigPath { get; set; } = string.Empty;
        public string TrainingFileListPath { get; set; } = string.Empty;
        public string TrainedModelPath { get; set; } = string.Empty;
        public string GeneratedDemoVocalPath { get; set; } = string.Empty;
        public string GeneratedDemoMixPath { get; set; } = string.Empty;
        public string SingerPackagePath { get; set; } = string.Empty;
        public string RegisteredSingerId { get; set; } = string.Empty;
        public string LastError { get; set; } = string.Empty;
        public List<SingerSetupCheckpoint> CompletedCheckpoints { get; set; } = new List<SingerSetupCheckpoint>();

        public bool HasCheckpoint(string checkpointName) {
            return CompletedCheckpoints.Exists(checkpoint =>
                string.Equals(checkpoint.Name, checkpointName, StringComparison.OrdinalIgnoreCase));
        }

        public void MarkCheckpoint(string checkpointName, Dictionary<string, string>? metadata = null) {
            CurrentCheckpoint = checkpointName;
            UpdatedAt = DateTimeOffset.UtcNow;
            CompletedCheckpoints.RemoveAll(checkpoint => checkpoint.Name == checkpointName);
            CompletedCheckpoints.Add(new SingerSetupCheckpoint {
                Name = checkpointName,
                CompletedAt = UpdatedAt,
                Metadata = metadata ?? new Dictionary<string, string>(),
            });
        }
    }
}
