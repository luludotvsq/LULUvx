#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Test.App.ViewModels {
    [Collection("MainWindowStartup")]
    public class TrackHeaderViewModelTest {
        public TrackHeaderViewModelTest() {
            DocManager.Inst.Initialize(Thread.CurrentThread, TaskScheduler.Current);
            DocManager.Inst.PostOnUIThread = action => action();
            DocManager.Inst.Recovered = false;
        }

        [AvaloniaFact]
        public void UpdatePresentationHidesSingerChromeForWaveOnlyTracks() {
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(new UProject()));
            var project = DocManager.Inst.Project;
            var audioTrack = new UTrack(project) { TrackNo = 1 };
            project.tracks.Add(audioTrack);
            project.parts.Add(new UWavePart { trackNo = 1 });

            var audioViewModel = new TrackHeaderViewModel(project.tracks[1]);
            audioViewModel.UpdatePresentation(trackHeight: 147);

            Assert.True(audioViewModel.IsAudioOnlyTrack);
            Assert.False(audioViewModel.IsAvatarVisible);
            Assert.False(audioViewModel.IsSingerVisible);
            Assert.False(audioViewModel.IsPhonemizerVisible);
            Assert.False(audioViewModel.IsRendererVisible);
            Assert.False(audioViewModel.ShowOverflowButton);

            var singerViewModel = new TrackHeaderViewModel(project.tracks[0]);
            singerViewModel.UpdatePresentation(trackHeight: 147);

            Assert.False(singerViewModel.IsAudioOnlyTrack);
            Assert.True(singerViewModel.IsAvatarVisible);
            Assert.True(singerViewModel.IsSingerVisible);
            Assert.True(singerViewModel.IsPhonemizerVisible);
            Assert.True(singerViewModel.IsRendererVisible);
            Assert.False(singerViewModel.ShowOverflowButton);
        }
    }
}
