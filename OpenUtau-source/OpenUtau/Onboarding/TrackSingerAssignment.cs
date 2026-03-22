using System;
using OpenUtau.Api;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using Serilog;

namespace OpenUtau.App.Onboarding {
    public static class TrackSingerAssignment {
        public static bool Apply(UTrack track, USinger singer) {
            if (track == null) {
                throw new ArgumentNullException(nameof(track));
            }
            if (track.Singer == singer) {
                return false;
            }

            DocManager.Inst.StartUndoGroup("command.track.singer");
            try {
                ApplyWithinActiveUndoGroup(track, singer);
            } finally {
                if (DocManager.Inst.HasOpenUndoGroup) {
                    DocManager.Inst.EndUndoGroup();
                }
            }

            MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
            return true;
        }

        internal static bool ApplyWithinActiveUndoGroup(UTrack track, USinger singer) {
            if (track == null) {
                throw new ArgumentNullException(nameof(track));
            }
            if (track.Singer == singer) {
                return false;
            }

            Log.Information("Loading Singer: {SingerName}", singer.Name);
            DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(DocManager.Inst.Project, track, singer));

            if (!string.IsNullOrEmpty(singer.Id) &&
                Preferences.Default.SingerPhonemizers.TryGetValue(singer.Id, out var phonemizerName) &&
                TryChangePhonemizer(track, phonemizerName)) {
            } else if (!string.IsNullOrEmpty(singer.DefaultPhonemizer)) {
                TryChangePhonemizer(track, singer.DefaultPhonemizer);
            }

            if (!singer.Found) {
                var settings = new URenderSettings();
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(DocManager.Inst.Project, track, settings));
            } else if (singer.SingerType != track.RendererSettings.Renderer?.SingerType) {
                var settings = new URenderSettings {
                    renderer = Renderers.GetDefaultRenderer(singer.SingerType),
                };
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(DocManager.Inst.Project, track, settings));
            }

            DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(track.TrackNo, true));
            UpdateRecentSingers(singer);
            return true;
        }

        static bool TryChangePhonemizer(UTrack track, string phonemizerName) {
            try {
                var factory = PhonemizerFactory.Get(phonemizerName);
                var phonemizer = factory?.Create();
                if (phonemizer != null) {
                    DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(DocManager.Inst.Project, track, phonemizer));
                    return true;
                }
            } catch (Exception e) {
                Log.Error(e, "Failed to load phonemizer {PhonemizerName}", phonemizerName);
            }
            return false;
        }

        static void UpdateRecentSingers(USinger singer) {
            if (string.IsNullOrEmpty(singer.Id) || !singer.Found) {
                return;
            }

            Preferences.Default.RecentSingers.Remove(singer.Id);
            Preferences.Default.RecentSingers.Insert(0, singer.Id);
            if (Preferences.Default.RecentSingers.Count > 16) {
                Preferences.Default.RecentSingers.RemoveRange(
                    16,
                    Preferences.Default.RecentSingers.Count - 16);
            }
            Preferences.Save();
        }
    }
}
