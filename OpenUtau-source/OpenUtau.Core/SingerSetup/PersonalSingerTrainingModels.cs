using System;
using Newtonsoft.Json;

namespace OpenUtau.Core.SingerSetup {
    public enum PersonalSingerTrainingSampleRate {
        Khz32,
        Khz40,
        Khz48,
    }

    public enum PersonalSingerTrainingModelVersion {
        V1,
        V2,
    }

    public sealed class PersonalSingerTrainingOptions {
        public PersonalSingerTrainingSampleRate SampleRate { get; init; } = PersonalSingerTrainingSampleRate.Khz40;
        public PersonalSingerTrainingModelVersion ModelVersion { get; init; } = PersonalSingerTrainingModelVersion.V2;
        public bool UsePitch { get; init; } = true;
        public string F0Method { get; init; } = "rmvpe";
        public int? CrepeHopLength { get; init; } = 64;
        public int WorkerCount { get; init; } = Math.Max(1, Environment.ProcessorCount / 2);
        public bool DisableParallelPreprocess { get; init; }
        public int SaveEveryEpoch { get; init; } = 100;
        public int TotalEpochs { get; init; } = 100;
        public int BatchSize { get; init; } = 4;
        public bool SaveEveryWeights { get; init; } = true;
        public bool KeepLatestCheckpointOnly { get; init; } = true;
        public bool CacheDatasetInGpu { get; init; }
        public int LogInterval { get; init; } = 11;
        public string? PreferredGpuIds { get; init; }
        public string? GeneratorPretrainPath { get; init; }
        public string? DiscriminatorPretrainPath { get; init; }

        [JsonIgnore]
        public string SampleRateTag => SampleRate switch {
            PersonalSingerTrainingSampleRate.Khz32 => "32k",
            PersonalSingerTrainingSampleRate.Khz48 => "48k",
            _ => "40k",
        };

        [JsonIgnore]
        public string VersionTag => ModelVersion == PersonalSingerTrainingModelVersion.V1 ? "v1" : "v2";

        [JsonIgnore]
        public int FeatureDimension => ModelVersion == PersonalSingerTrainingModelVersion.V1 ? 256 : 768;
    }

    public sealed class PersonalSingerTrainingPlan {
        public string SessionId { get; init; } = string.Empty;
        public string SingerName { get; init; } = string.Empty;
        public PersonalSingerTrainingOptions Options { get; init; } = new PersonalSingerTrainingOptions();
        public string RuntimeRoot { get; init; } = string.Empty;
        public string PythonExePath { get; init; } = string.Empty;
        public string ExperimentName { get; init; } = string.Empty;
        public string ExperimentDirectory { get; init; } = string.Empty;
        public string DatasetPath { get; init; } = string.Empty;
        public string ConfigTemplatePath { get; init; } = string.Empty;
        public string ConfigPath { get; init; } = string.Empty;
        public string GroundTruthWavsDirectory { get; init; } = string.Empty;
        public string Mono16kDirectory { get; init; } = string.Empty;
        public string F0Directory { get; init; } = string.Empty;
        public string F0NsfDirectory { get; init; } = string.Empty;
        public string FeatureDirectory { get; init; } = string.Empty;
        public string FileListPath { get; init; } = string.Empty;
        public string WeightRoot { get; init; } = string.Empty;
        public string ExpectedModelPath { get; init; } = string.Empty;
        public string MuteRoot { get; init; } = string.Empty;
        public string PlanPath { get; init; } = string.Empty;
    }

    public sealed class PersonalSingerTrainingStageResult {
        public SingerSetupSession Session { get; init; } = new SingerSetupSession();
        public PersonalSingerTrainingPlan Plan { get; init; } = new PersonalSingerTrainingPlan();
    }
}
