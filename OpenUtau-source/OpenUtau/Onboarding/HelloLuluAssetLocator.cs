using System;
using System.IO;

namespace OpenUtau.App.Onboarding {
    public static class HelloLuluAssetLocator {
        static readonly string onboardingAssetRoot =
            Path.Combine(AppContext.BaseDirectory, "OnboardingAssets");
        const string resourceRoot = "avares://LULUvx";

        public static string GetPortraitResource(string portraitKey) => portraitKey switch {
            "lulu1" => $"{resourceRoot}/OnboardingAssets/Images/lulu1.png",
            "lulu2" => $"{resourceRoot}/OnboardingAssets/Images/lulu2.png",
            "lulu3" => $"{resourceRoot}/OnboardingAssets/Images/lulu3.png",
            "lulu4" => $"{resourceRoot}/OnboardingAssets/Images/lulu4.png",
            _ => $"{resourceRoot}/Assets/LULUvx.png",
        };

        public static (string AcapellaPath, string InstrumentalPath) GetStarstruckOnboardingLoopSources() =>
            (GetStarstruckAcapellaPath(), GetStarstruckInstrumentalPath());

        public static string GetStarstruckAcapellaPath() =>
            ResolveAudioPath("Starstruck acapella.wav");

        public static string GetStarstruckInstrumentalPath() =>
            ResolveAudioPath("Starstruck INST.wav");

        static string ResolveAudioPath(string fileName) {
            return Path.Combine(onboardingAssetRoot, "Audio", fileName);
        }
    }
}
