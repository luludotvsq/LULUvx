#nullable enable
using System;
using System.Reflection;
using Avalonia.Headless.XUnit;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core.SingerSetup;
using Xunit;

namespace OpenUtau.Test.App.Views {
    [Collection("MainWindowStartup")]
    public class MainWindowOnboardingRegressionTest {
        [AvaloniaFact]
        public void StaleStage1ProgressCannotRepaintReadyCardBackToWorking() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
            viewModel.HelloLuluOnboarding.Start(replay: false, pendingSession: null);
            var runId = window.BeginHelloLuluStage1Run();
            viewModel.HelloLuluOnboarding.ShowStage1Ready(
                "Stage 1 is ready",
                "Your voice model is ready.",
                "Saved demo: Starstruck demo.wav");
            window.InvalidateHelloLuluStage1Run(runId);

            var applied = window.TryApplyHelloLuluStage1Working(
                runId,
                session: null,
                update: new SingerSetupProgressInfo {
                    StageKey = SingerSetupCheckpointNames.DemoMixCreated,
                    Message = "stale progress",
                });

            Assert.False(applied);
            Assert.Equal("Stage 1 is ready", viewModel.HelloLuluOnboarding.StageCardTitle);
            Assert.Equal("Ready", viewModel.HelloLuluOnboarding.StageCardStatusLabel);
        }
    }
}
