namespace OpenUtau.Core.SingerSetup {
    public enum PersonalSingerWorkflowStep {
        None,
        PrepareDataset,
        PrepareTrainingWorkspace,
        TrainVoiceModel,
        BuildSampleSinger,
        GenerateStage1Demo,
        BuildSingerPackage,
        Completed,
    }

    public enum PersonalSingerWorkflowStage {
        None,
        VoiceInput,
        Dataset,
        TrainingSetup,
        VoiceTraining,
        SampleBuild,
        SingerBuild,
        Installed,
    }

    public sealed class PersonalSingerWorkflowPlan {
        public PersonalSingerWorkflowStep NextStep { get; init; }
        public PersonalSingerWorkflowStage CurrentStage { get; init; }
    }

    public sealed class PersonalSingerWorkflowPlanner {
        public PersonalSingerWorkflowPlan BuildPlan(SingerSetupSession? session) {
            if (session == null) {
                return new PersonalSingerWorkflowPlan {
                    NextStep = PersonalSingerWorkflowStep.None,
                    CurrentStage = PersonalSingerWorkflowStage.None,
                };
            }

            return new PersonalSingerWorkflowPlan {
                NextStep = GetNextStep(session),
                CurrentStage = MapCheckpointToStage(session.CurrentCheckpoint),
            };
        }

        public static PersonalSingerWorkflowStage MapCheckpointToStage(string? checkpointName) {
            return checkpointName switch {
                SingerSetupCheckpointNames.VoiceInputValidated => PersonalSingerWorkflowStage.VoiceInput,
                SingerSetupCheckpointNames.DatasetPrepared => PersonalSingerWorkflowStage.Dataset,
                SingerSetupCheckpointNames.TrainingWorkspacePrepared => PersonalSingerWorkflowStage.TrainingSetup,
                SingerSetupCheckpointNames.DatasetPreprocessed => PersonalSingerWorkflowStage.VoiceTraining,
                SingerSetupCheckpointNames.PitchExtracted => PersonalSingerWorkflowStage.VoiceTraining,
                SingerSetupCheckpointNames.FeaturesExtracted => PersonalSingerWorkflowStage.VoiceTraining,
                SingerSetupCheckpointNames.TrainingFileListCreated => PersonalSingerWorkflowStage.VoiceTraining,
                SingerSetupCheckpointNames.ModelTrained => PersonalSingerWorkflowStage.VoiceTraining,
                SingerSetupCheckpointNames.PackageBaseCopied => PersonalSingerWorkflowStage.SampleBuild,
                SingerSetupCheckpointNames.ConversionManifestCreated => PersonalSingerWorkflowStage.SampleBuild,
                SingerSetupCheckpointNames.RepresentativeSubsetConverted => PersonalSingerWorkflowStage.SampleBuild,
                SingerSetupCheckpointNames.FullConversionManifestCreated => PersonalSingerWorkflowStage.SingerBuild,
                SingerSetupCheckpointNames.FullSingerConverted => PersonalSingerWorkflowStage.SingerBuild,
                SingerSetupCheckpointNames.SingerRegistered => PersonalSingerWorkflowStage.Installed,
                _ => PersonalSingerWorkflowStage.None,
            };
        }

        static PersonalSingerWorkflowStep GetNextStep(SingerSetupSession session) {
            if (session.Choice != SingerSetupChoice.BuildMyOwnSinger ||
                !session.HasCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated)) {
                return PersonalSingerWorkflowStep.None;
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.DatasetPrepared)) {
                return PersonalSingerWorkflowStep.PrepareDataset;
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared)) {
                return PersonalSingerWorkflowStep.PrepareTrainingWorkspace;
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.ModelTrained)) {
                return PersonalSingerWorkflowStep.TrainVoiceModel;
            }
            if (!session.HasCheckpoint(SingerSetupCheckpointNames.FullSingerConverted) ||
                !session.HasCheckpoint(SingerSetupCheckpointNames.SingerRegistered)) {
                return PersonalSingerWorkflowStep.BuildSingerPackage;
            }
            return PersonalSingerWorkflowStep.Completed;
        }
    }
}
