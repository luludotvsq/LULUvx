#nullable enable
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.Core.SingerSetup {
    public class PersonalSingerWorkflowPlannerTest {
        readonly PersonalSingerWorkflowPlanner planner = new PersonalSingerWorkflowPlanner();

        [Fact]
        public void BuildPlanAdvancesThroughGuidedWorkflow() {
            var session = new SingerSetupSession {
                Choice = SingerSetupChoice.BuildMyOwnSinger,
            };

            Assert.Equal(PersonalSingerWorkflowStep.None, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.VoiceInputValidated);
            Assert.Equal(PersonalSingerWorkflowStep.PrepareDataset, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.DatasetPrepared);
            Assert.Equal(PersonalSingerWorkflowStep.PrepareTrainingWorkspace, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.TrainingWorkspacePrepared);
            Assert.Equal(PersonalSingerWorkflowStep.TrainVoiceModel, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.ModelTrained);
            Assert.Equal(PersonalSingerWorkflowStep.BuildSingerPackage, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.FullSingerConverted);
            Assert.Equal(PersonalSingerWorkflowStep.BuildSingerPackage, planner.BuildPlan(session).NextStep);

            session.MarkCheckpoint(SingerSetupCheckpointNames.SingerRegistered);
            var completed = planner.BuildPlan(session);
            Assert.Equal(PersonalSingerWorkflowStep.Completed, completed.NextStep);
            Assert.Equal(PersonalSingerWorkflowStage.Installed, completed.CurrentStage);
        }

        [Theory]
        [InlineData(SingerSetupCheckpointNames.DatasetPreprocessed)]
        [InlineData(SingerSetupCheckpointNames.PitchExtracted)]
        [InlineData(SingerSetupCheckpointNames.FeaturesExtracted)]
        [InlineData(SingerSetupCheckpointNames.TrainingFileListCreated)]
        [InlineData(SingerSetupCheckpointNames.ModelTrained)]
        public void MapCheckpointToStageCollapsesTrainingInternals(string checkpoint) {
            Assert.Equal(
                PersonalSingerWorkflowStage.VoiceTraining,
                PersonalSingerWorkflowPlanner.MapCheckpointToStage(checkpoint));
        }

        [Theory]
        [InlineData(SingerSetupCheckpointNames.PackageBaseCopied)]
        [InlineData(SingerSetupCheckpointNames.ConversionManifestCreated)]
        [InlineData(SingerSetupCheckpointNames.RepresentativeSubsetConverted)]
        public void MapCheckpointToStageCollapsesSampleBuildInternals(string checkpoint) {
            Assert.Equal(
                PersonalSingerWorkflowStage.SampleBuild,
                PersonalSingerWorkflowPlanner.MapCheckpointToStage(checkpoint));
        }
    }
}
