#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using OpenUtau.App.Onboarding;
using OpenUtau.Core;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Test.App.Onboarding {
    [Collection("MainWindowStartup")]
    public class HelloLuluProjectHandoffServiceTest : System.IDisposable {
        readonly Dictionary<string, USinger> singersBackup;
        readonly List<string> recentSingersBackup;

        public HelloLuluProjectHandoffServiceTest() {
            DocManager.Inst.Initialize(Thread.CurrentThread, TaskScheduler.Current);
            DocManager.Inst.PostOnUIThread = action => action();
            DocManager.Inst.Recovered = false;
            singersBackup = SingerManager.Inst.Singers.ToDictionary(pair => pair.Key, pair => pair.Value);
            recentSingersBackup = Preferences.Default.RecentSingers.ToList();
        }

        [AvaloniaFact]
        public void ApplySuccessfulSingerSetupResultCreatesTrackTwoAndAssignsTargetSingers() {
            ConfigureSingers(
                new DummySinger(ProductDefaults.DefaultSingerId, ProductDefaults.DefaultPhonemizer),
                new DummySinger("MyVoice", typeof(OpenUtau.Core.DefaultPhonemizer).FullName!));
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(new UProject()));
            var session = new SingerSetupSession {
                RegisteredSingerId = "MyVoice",
            };

            CreateService().ApplySuccessfulSingerSetupResult(session);

            Assert.Equal(2, DocManager.Inst.Project.tracks.Count);
            Assert.Equal("Track1", DocManager.Inst.Project.tracks[0].TrackName);
            Assert.Equal("Track2", DocManager.Inst.Project.tracks[1].TrackName);
            Assert.Equal("MyVoice", DocManager.Inst.Project.tracks[0].Singer.Id);
            Assert.Equal(ProductDefaults.DefaultSingerId, DocManager.Inst.Project.tracks[1].Singer.Id);
        }

        [AvaloniaFact]
        public void ApplySuccessfulSingerSetupResultLeavesUnexpectedExtraTracksUntouched() {
            ConfigureSingers(
                new DummySinger(ProductDefaults.DefaultSingerId, ProductDefaults.DefaultPhonemizer),
                new DummySinger("MyVoice", typeof(OpenUtau.Core.DefaultPhonemizer).FullName!),
                new DummySinger("ExtraSinger", typeof(OpenUtau.Core.DefaultPhonemizer).FullName!));
            var project = new UProject();
            var extraTrack = new UTrack(project) {
                TrackNo = 1,
                TrackName = "Track2",
                Singer = SingerManager.Inst.GetSinger("ExtraSinger"),
            };
            project.tracks.Add(extraTrack);
            var thirdTrack = new UTrack(project) {
                TrackNo = 2,
                TrackName = "Track3",
                Singer = SingerManager.Inst.GetSinger("ExtraSinger"),
            };
            project.tracks.Add(thirdTrack);
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(project));
            var session = new SingerSetupSession {
                RegisteredSingerId = "MyVoice",
            };

            CreateService().ApplySuccessfulSingerSetupResult(session);

            Assert.Equal(3, DocManager.Inst.Project.tracks.Count);
            Assert.Equal("Track3", DocManager.Inst.Project.tracks[2].TrackName);
            Assert.Equal("ExtraSinger", DocManager.Inst.Project.tracks[2].Singer.Id);
        }

        [AvaloniaFact]
        public void ApplySuccessfulSingerSetupResultThrowsWhenRegisteredSingerCannotBeResolved() {
            ConfigureSingers(new DummySinger(ProductDefaults.DefaultSingerId, ProductDefaults.DefaultPhonemizer));
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(new UProject()));
            var session = new SingerSetupSession {
                RegisteredSingerId = "MissingSinger",
            };

            var exception = Assert.Throws<SingerSetupUserFacingException>(
                () => CreateService().ApplySuccessfulSingerSetupResult(session));

            Assert.Equal("I hit a snag in Stage 2", exception.UserTitle);
        }

        public void Dispose() {
            Preferences.Default.RecentSingers.Clear();
            Preferences.Default.RecentSingers.AddRange(recentSingersBackup);
            SingerManager.Inst.Singers.Clear();
            foreach (var pair in singersBackup) {
                SingerManager.Inst.Singers[pair.Key] = pair.Value;
            }
            DocManager.Inst.Recovered = false;
        }

        static void ConfigureSingers(params USinger[] singers) {
            SingerManager.Inst.Singers.Clear();
            foreach (var singer in singers) {
                SingerManager.Inst.Singers[singer.Id] = singer;
            }
        }

        static HelloLuluProjectHandoffService CreateService() {
            return new HelloLuluProjectHandoffService(
                refreshSingers: () => { },
                singerResolver: singerId => SingerManager.Inst.GetSinger(singerId));
        }

        sealed class DummySinger : USinger {
            readonly string id;
            readonly string defaultPhonemizer;

            public DummySinger(string id, string defaultPhonemizer) {
                this.id = id;
                this.defaultPhonemizer = defaultPhonemizer;
                found = true;
                loaded = true;
            }

            public override string Id => id;
            public override string Name => id;
            public override USingerType SingerType => USingerType.Classic;
            public override string DefaultPhonemizer => defaultPhonemizer;
        }
    }
}
