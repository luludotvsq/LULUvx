#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using NAudio.Wave;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Test.App.ViewModels {
    [Collection("MainWindowStartup")]
    public class MainWindowViewModelTest : IDisposable {
        readonly string rootPath;
        readonly string originalRecoveryPath;

        public MainWindowViewModelTest() {
            rootPath = Path.Combine(Path.GetTempPath(), "luluvx-main-window-vm-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rootPath);
            originalRecoveryPath = Preferences.Default.RecoveryPath;
            Preferences.Default.RecoveryPath = string.Empty;
            DocManager.Inst.Initialize(Thread.CurrentThread, TaskScheduler.Current);
            DocManager.Inst.PostOnUIThread = action => action();
            DocManager.Inst.Recovered = false;
        }

        [Fact]
        public void InitProjectUsesEditorShellForCleanStartup() {
            var viewModel = CreateViewModel();

            viewModel.InitProject();

            Assert.Equal(1, viewModel.Page);
            Assert.True(viewModel.CanShowHelloLuluOnStartup);
            Assert.False(viewModel.HasRecovery);
        }

        [Fact]
        public void InitProjectShowsOnboardingEvenAfterUseLuluNowWasRecorded() {
            var setupService = CreateSetupService();
            setupService.RecordUseLuluNow();
            var viewModel = CreateViewModel(setupService);

            viewModel.InitProject();

            Assert.Equal(1, viewModel.Page);
            Assert.True(viewModel.CanShowHelloLuluOnStartup);
            Assert.False(viewModel.HasRecovery);
        }

        [Fact]
        public void InitProjectRecoversProjectDirectlyWhenRecoveryExists() {
            var recoveryPath = Path.Combine(rootPath, "recovery.luluvx");
            Ustx.Save(recoveryPath, Ustx.Create());
            Preferences.Default.RecoveryPath = recoveryPath;
            var viewModel = CreateViewModel();

            viewModel.InitProject();

            Assert.Equal(1, viewModel.Page);
            Assert.False(viewModel.HasRecovery);
            Assert.False(viewModel.CanShowHelloLuluOnStartup);
            Assert.Equal(recoveryPath, DocManager.Inst.Project.FilePath);
        }

        [Fact]
        public void InitProjectOpensLaunchArgumentProjectWithoutOnboarding() {
            var projectPath = Path.Combine(rootPath, "launch-target.luluvx");
            Ustx.Save(projectPath, Ustx.Create());
            var viewModel = CreateViewModel(
                commandLineArgsProvider: () => new[] { "LULUvx.exe", projectPath });

            viewModel.InitProject();

            Assert.Equal(1, viewModel.Page);
            Assert.False(viewModel.CanShowHelloLuluOnStartup);
            Assert.Equal(projectPath, DocManager.Inst.Project.FilePath);
        }

        [Fact]
        public void ShowAndHideHelloLuluOverlayToggleBlockingState() {
            var viewModel = CreateViewModel();

            viewModel.ShowHelloLuluOverlay(replay: true);

            Assert.Equal(1, viewModel.Page);
            Assert.True(viewModel.IsHelloLuluOverlayVisible);
            Assert.True(viewModel.IsOnboardingBlockingEditor);
            Assert.True(viewModel.IsHelloLuluReplay);

            viewModel.HideHelloLuluOverlay();

            Assert.False(viewModel.IsHelloLuluOverlayVisible);
            Assert.False(viewModel.IsOnboardingBlockingEditor);
            Assert.False(viewModel.IsHelloLuluReplay);
        }

        [AvaloniaFact]
        public void ImportAudioCreatesWavePartOnDedicatedTrack() {
            var audioPath = Path.Combine(rootPath, "import.wav");
            WriteWave(audioPath, 44100);
            var viewModel = CreateViewModel();

            viewModel.ImportAudio(audioPath);

            Assert.Equal(2, DocManager.Inst.Project.tracks.Count);
            var wavePart = Assert.IsType<UWavePart>(Assert.Single(DocManager.Inst.Project.parts));
            Assert.Equal(audioPath, wavePart.FilePath);
            Assert.Equal(1, wavePart.trackNo);
            Assert.Equal(1, DocManager.Inst.Project.tracks[1].TrackNo);
        }

        public void Dispose() {
            Preferences.Default.RecoveryPath = originalRecoveryPath;
            DocManager.Inst.Recovered = false;
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, recursive: true);
            }
        }

        PersonalSingerSetupService CreateSetupService() {
            var sessionStore = new SingerSetupSessionStore(rootPath: rootPath);
            return new PersonalSingerSetupService(sessionStore: sessionStore);
        }

        MainWindowViewModel CreateViewModel(
            PersonalSingerSetupService? setupService = null,
            Func<string[]>? commandLineArgsProvider = null) {
            return new MainWindowViewModel(
                personalSingerSetupService: setupService ?? CreateSetupService(),
                commandLineArgsProvider: commandLineArgsProvider);
        }

        static void WriteWave(string path, int sampleRate) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new WaveFileWriter(path, new WaveFormat(sampleRate, 16, 1));
            writer.Write(new byte[sampleRate / 10 * 2], 0, sampleRate / 10 * 2);
        }
    }
}
