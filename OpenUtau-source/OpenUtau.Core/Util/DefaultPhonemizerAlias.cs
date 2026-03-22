using System;
using OpenUtau.Api;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;

namespace LULUvx.Core {
    [Phonemizer("LULUvx Default Phonemizer", "DEFAULT", language: "EN")]
    public class DefaultPhonemizer : Phonemizer {
        const string currentEnXsampaType =
            "OpenUtau.Plugin.Builtin.EnXSampaPhonemizer, LULUvx.Plugin.Builtin";
        const string legacyEnXsampaType =
            "OpenUtau.Plugin.Builtin.EnXSampaPhonemizer, OpenUtau.Plugin.Builtin";

        Phonemizer? inner;
        USinger? singer;

        public override void SetSinger(USinger singer) {
            this.singer = singer;
            var phonemizer = EnsureInner();
            phonemizer.SetSinger(singer);
        }

        public override void SetUp(Note[][] notes, UProject project, UTrack track) {
            var phonemizer = EnsureInner();
            ApplySharedState(phonemizer);
            phonemizer.SetUp(notes, project, track);
        }

        public override Result Process(
            Note[] notes,
            Note? prev,
            Note? next,
            Note? prevNeighbour,
            Note? nextNeighbour,
            Note[] prevNeighbours) {
            var phonemizer = EnsureInner();
            ApplySharedState(phonemizer);
            return phonemizer.Process(notes, prev, next, prevNeighbour, nextNeighbour, prevNeighbours);
        }

        public override void CleanUp() {
            inner?.CleanUp();
        }

        Phonemizer EnsureInner() {
            if (inner != null) {
                return inner;
            }
            inner = CreateInnerPhonemizer();
            ApplySharedState(inner);
            return inner;
        }

        void ApplySharedState(Phonemizer phonemizer) {
            phonemizer.Testing = Testing;
            if (singer != null) {
                phonemizer.SetSinger(singer);
            }
            if (timeAxis != null) {
                phonemizer.SetTiming(timeAxis);
            }
        }

        static Phonemizer CreateInnerPhonemizer() {
            var type = Type.GetType(currentEnXsampaType, throwOnError: false) ??
                Type.GetType(legacyEnXsampaType, throwOnError: false);
            if (type != null && typeof(Phonemizer).IsAssignableFrom(type)) {
                var factory = PhonemizerFactory.Get(type);
                if (factory != null) {
                    return factory.Create();
                }
            }
            return new global::OpenUtau.Core.DefaultPhonemizer();
        }
    }
}
