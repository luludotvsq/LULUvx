using System;
using System.Collections.Generic;
using OpenUtau.Api;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.Util {
    public static class ProductDefaults {
        public const string DefaultSingerId = "LULU";
        public const string DefaultPhonemizer = "LULUvx.Core.DefaultPhonemizer";
        const string LegacyDefaultSingerId = "LULULTEV2";
        static readonly string stockDefaultPhonemizer = typeof(global::OpenUtau.Core.DefaultPhonemizer).FullName!;

        public static bool ApplyTo(Preferences.SerializablePreferences prefs) {
            bool changed = false;
            if (prefs.RecentSingers == null) {
                prefs.RecentSingers = new List<string>();
            }
            if (prefs.SingerPhonemizers == null) {
                prefs.SingerPhonemizers = new Dictionary<string, string>();
            }
            changed |= MoveToFront(prefs.RecentSingers, DefaultSingerId);
            if (!prefs.SingerPhonemizers.TryGetValue(DefaultSingerId, out var phonemizer)
                || phonemizer != DefaultPhonemizer) {
                prefs.SingerPhonemizers[DefaultSingerId] = DefaultPhonemizer;
                changed = true;
            }
            return changed;
        }

        public static void ApplyToProject(UProject project) {
            foreach (var track in project.tracks) {
                ApplyToTrack(track);
            }
        }

        public static bool ApplyCompatibilityToLoadedProject(UProject project) {
            bool changed = false;
            foreach (var track in project.tracks) {
                changed |= ApplyCompatibilityToLoadedTrack(track);
            }
            if (changed) {
                project.ValidateFull();
            }
            return changed;
        }

        public static void ApplyToTrack(UTrack track) {
            if (track == null) {
                return;
            }
            if (track.Singer == null && string.IsNullOrWhiteSpace(track.singer)) {
                var singer = SingerManager.Inst.GetSinger(DefaultSingerId);
                if (singer != null) {
                    track.Singer = singer;
                    track.singer = singer.Id;
                }
            }
            if (track.RendererSettings == null) {
                track.RendererSettings = new URenderSettings();
            }
            if (IsBuiltInLuluTrack(track) && ShouldUseBuiltInLuluPhonemizer(track)) {
                if (TryCreateDefaultPhonemizer(out var phonemizer)) {
                    track.Phonemizer = phonemizer;
                }
                track.phonemizer = DefaultPhonemizer;
            }
            if (track.Singer != null && track.Singer.Found && string.IsNullOrWhiteSpace(track.RendererSettings.renderer)) {
                track.RendererSettings.renderer = Renderers.GetDefaultRenderer(track.Singer.SingerType);
            }
        }

        static bool ApplyCompatibilityToLoadedTrack(UTrack track) {
            bool changed = false;
            if (track == null) {
                return false;
            }
            if (HasLegacySingerId(track)) {
                var singer = SingerManager.Inst.GetSinger(DefaultSingerId);
                track.Singer = singer ?? USinger.CreateMissing(DefaultSingerId);
                track.singer = DefaultSingerId;
                changed = true;
            }
            if (!IsBuiltInLuluTrack(track)) {
                return changed;
            }
            if (ShouldUseBuiltInLuluPhonemizer(track)) {
                if (TryCreateDefaultPhonemizer(out var phonemizer) &&
                    track.Phonemizer?.GetType().FullName != phonemizer.GetType().FullName) {
                    track.Phonemizer = phonemizer;
                    changed = true;
                }
                if (!string.Equals(track.phonemizer, DefaultPhonemizer, StringComparison.Ordinal)) {
                    track.phonemizer = DefaultPhonemizer;
                    changed = true;
                }
            }
            if (track.RendererSettings == null) {
                track.RendererSettings = new URenderSettings();
                changed = true;
            }
            if (track.Singer != null && track.Singer.Found && string.IsNullOrWhiteSpace(track.RendererSettings.renderer)) {
                track.RendererSettings.renderer = Renderers.GetDefaultRenderer(track.Singer.SingerType);
                changed = true;
            }
            return changed;
        }

        static bool HasLegacySingerId(UTrack track) {
            return string.Equals(track.Singer?.Id, LegacyDefaultSingerId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(track.singer, LegacyDefaultSingerId, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsBuiltInLuluTrack(UTrack track) {
            return string.Equals(track.Singer?.Id, DefaultSingerId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(track.singer, DefaultSingerId, StringComparison.OrdinalIgnoreCase);
        }

        static bool ShouldUseBuiltInLuluPhonemizer(UTrack track) {
            var phonemizerName = track.Phonemizer?.GetType().FullName ?? track.phonemizer;
            return string.IsNullOrWhiteSpace(phonemizerName) ||
                string.Equals(phonemizerName, DefaultPhonemizer, StringComparison.Ordinal) ||
                string.Equals(phonemizerName, stockDefaultPhonemizer, StringComparison.Ordinal);
        }

        static bool TryCreateDefaultPhonemizer(out Phonemizer phonemizer) {
            phonemizer = null!;
            var factory = PhonemizerFactory.Get(DefaultPhonemizer) ??
                PhonemizerFactory.Get(typeof(global::LULUvx.Core.DefaultPhonemizer));
            if (factory == null) {
                return false;
            }
            phonemizer = factory.Create();
            return true;
        }

        static bool MoveToFront(List<string> items, string value) {
            int index = items.IndexOf(value);
            if (index == 0) {
                return false;
            }
            if (index > 0) {
                items.RemoveAt(index);
            }
            items.Insert(0, value);
            return true;
        }
    }
}
