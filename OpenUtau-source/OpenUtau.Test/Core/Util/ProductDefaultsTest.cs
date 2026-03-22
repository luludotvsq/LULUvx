using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.Util {
    public class ProductDefaultsTest {
        static readonly object singerManagerLock = new object();

        [Fact]
        public void ApplyToNormalizesPreferences() {
            var prefs = new Preferences.SerializablePreferences {
                RecentSingers = new List<string> { "Legacy English Singer", ProductDefaults.DefaultSingerId },
                SingerPhonemizers = new Dictionary<string, string>(),
            };

            var changed = ProductDefaults.ApplyTo(prefs);

            Assert.True(changed);
            Assert.Equal(ProductDefaults.DefaultSingerId, prefs.RecentSingers.First());
            Assert.Equal(ProductDefaults.DefaultPhonemizer, prefs.SingerPhonemizers[ProductDefaults.DefaultSingerId]);
        }

        [Fact]
        public void ApplyToTrackAssignsDefaultSingerWhenAvailable() {
            lock (singerManagerLock) {
                var singers = SingerManager.Inst.Singers;
                var backup = singers.ToDictionary(pair => pair.Key, pair => pair.Value);
                try {
                    singers.Clear();
                    singers[ProductDefaults.DefaultSingerId] = new DummySinger();

                    var track = new UTrack("Track1");

                    Assert.NotNull(track.Singer);
                    Assert.Equal(ProductDefaults.DefaultSingerId, track.Singer.Id);
                    Assert.Equal(ProductDefaults.DefaultPhonemizer, track.Phonemizer.GetType().FullName);
                } finally {
                    singers.Clear();
                    foreach (var pair in backup) {
                        singers[pair.Key] = pair.Value;
                    }
                }
            }
        }

        [Fact]
        public void UstxCreateAssignsDefaultSingerToFirstTrack() {
            lock (singerManagerLock) {
                var singers = SingerManager.Inst.Singers;
                var backup = singers.ToDictionary(pair => pair.Key, pair => pair.Value);
                try {
                    singers.Clear();
                    singers[ProductDefaults.DefaultSingerId] = new DummySinger();

                    var project = Format.Ustx.Create();

                    Assert.Single(project.tracks);
                    Assert.NotNull(project.tracks[0].Singer);
                    Assert.Equal(ProductDefaults.DefaultSingerId, project.tracks[0].Singer.Id);
                    Assert.Equal(ProductDefaults.DefaultPhonemizer, project.tracks[0].Phonemizer.GetType().FullName);
                } finally {
                    singers.Clear();
                    foreach (var pair in backup) {
                        singers[pair.Key] = pair.Value;
                    }
                }
            }
        }

        [Fact]
        public void ApplyToTrackPreservesPreconfiguredSingerAndPhonemizer() {
            lock (singerManagerLock) {
                var singers = SingerManager.Inst.Singers;
                var backup = singers.ToDictionary(pair => pair.Key, pair => pair.Value);
                try {
                    singers.Clear();
                    singers[ProductDefaults.DefaultSingerId] = new DummySinger(ProductDefaults.DefaultSingerId);
                    var stockPhonemizer = PhonemizerFactory.Get(typeof(OpenUtau.Core.DefaultPhonemizer)).Create();

                    var track = new UTrack("Track1") {
                        Singer = new DummySinger("ThirdPartySinger"),
                        Phonemizer = stockPhonemizer,
                    };
                    track.singer = "ThirdPartySinger";
                    track.phonemizer = stockPhonemizer.GetType().FullName;

                    ProductDefaults.ApplyToTrack(track);

                    Assert.NotNull(track.Singer);
                    Assert.Equal("ThirdPartySinger", track.Singer.Id);
                    Assert.Equal("ThirdPartySinger", track.singer);
                    Assert.Equal(typeof(OpenUtau.Core.DefaultPhonemizer).FullName, track.phonemizer);
                    Assert.Equal(typeof(OpenUtau.Core.DefaultPhonemizer).FullName, track.Phonemizer.GetType().FullName);
                } finally {
                    singers.Clear();
                    foreach (var pair in backup) {
                        singers[pair.Key] = pair.Value;
                    }
                }
            }
        }

        [Fact]
        public void ApplyCompatibilityToLoadedProjectPreservesThirdPartySinger() {
            lock (singerManagerLock) {
                var singers = SingerManager.Inst.Singers;
                var backup = singers.ToDictionary(pair => pair.Key, pair => pair.Value);
                try {
                    singers.Clear();
                    singers[ProductDefaults.DefaultSingerId] = new DummySinger(ProductDefaults.DefaultSingerId);
                    var project = new UProject();
                    var thirdPartySinger = new DummySinger("ThirdPartySinger");
                    project.tracks[0].Singer = thirdPartySinger;
                    project.tracks[0].singer = thirdPartySinger.Id;
                    project.tracks[0].Phonemizer = PhonemizerFactory.Get(typeof(OpenUtau.Core.DefaultPhonemizer)).Create();
                    project.tracks[0].phonemizer = typeof(OpenUtau.Core.DefaultPhonemizer).FullName;

                    var changed = ProductDefaults.ApplyCompatibilityToLoadedProject(project);

                    Assert.False(changed);
                    Assert.Equal("ThirdPartySinger", project.tracks[0].Singer.Id);
                    Assert.Equal("ThirdPartySinger", project.tracks[0].singer);
                    Assert.Equal(typeof(OpenUtau.Core.DefaultPhonemizer).FullName, project.tracks[0].phonemizer);
                } finally {
                    singers.Clear();
                    foreach (var pair in backup) {
                        singers[pair.Key] = pair.Value;
                    }
                }
            }
        }

        [Fact]
        public void ApplyCompatibilityToLoadedProjectNormalizesLegacyLuluTrack() {
            lock (singerManagerLock) {
                var singers = SingerManager.Inst.Singers;
                var backup = singers.ToDictionary(pair => pair.Key, pair => pair.Value);
                try {
                    singers.Clear();
                    singers[ProductDefaults.DefaultSingerId] = new DummySinger(ProductDefaults.DefaultSingerId);
                    var project = new UProject();
                    project.tracks[0].Singer = new DummySinger("LULULTEV2");
                    project.tracks[0].singer = "LULULTEV2";
                    project.tracks[0].Phonemizer = PhonemizerFactory.Get(typeof(OpenUtau.Core.DefaultPhonemizer)).Create();
                    project.tracks[0].phonemizer = typeof(OpenUtau.Core.DefaultPhonemizer).FullName;

                    var changed = ProductDefaults.ApplyCompatibilityToLoadedProject(project);

                    Assert.True(changed);
                    Assert.Equal(ProductDefaults.DefaultSingerId, project.tracks[0].Singer.Id);
                    Assert.Equal(ProductDefaults.DefaultSingerId, project.tracks[0].singer);
                    Assert.Equal(ProductDefaults.DefaultPhonemizer, project.tracks[0].phonemizer);
                    Assert.Equal(ProductDefaults.DefaultPhonemizer, project.tracks[0].Phonemizer.GetType().FullName);
                } finally {
                    singers.Clear();
                    foreach (var pair in backup) {
                        singers[pair.Key] = pair.Value;
                    }
                }
            }
        }

        class DummySinger : USinger {
            readonly string id;

            public DummySinger(string id = ProductDefaults.DefaultSingerId) {
                this.id = id;
                found = true;
                loaded = true;
            }

            public override string Id => id;
            public override string Name => id;
            public override USingerType SingerType => USingerType.Classic;
        }
    }
}
