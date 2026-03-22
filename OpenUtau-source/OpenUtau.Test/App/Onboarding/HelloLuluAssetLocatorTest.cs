#nullable enable
using OpenUtau.App.Onboarding;
using Xunit;

namespace OpenUtau.Test.App.Onboarding {
    public class HelloLuluAssetLocatorTest {
        [Theory]
        [InlineData("lulu1", "avares://LULUvx/OnboardingAssets/Images/lulu1.png")]
        [InlineData("lulu2", "avares://LULUvx/OnboardingAssets/Images/lulu2.png")]
        [InlineData("lulu3", "avares://LULUvx/OnboardingAssets/Images/lulu3.png")]
        [InlineData("lulu4", "avares://LULUvx/OnboardingAssets/Images/lulu4.png")]
        public void PortraitsUsePackUriResources(string portraitKey, string expectedUri) {
            Assert.Equal(expectedUri, HelloLuluAssetLocator.GetPortraitResource(portraitKey));
        }

        [Fact]
        public void UnknownPortraitFallsBackToBundledAppImage() {
            Assert.Equal(
                "avares://LULUvx/Assets/LULUvx.png",
                HelloLuluAssetLocator.GetPortraitResource("missing"));
        }

        [Fact]
        public void OnboardingLoopUsesDedicatedStarstruckStemPaths() {
            var stemPaths = HelloLuluAssetLocator.GetStarstruckOnboardingLoopSources();

            Assert.EndsWith(
                "OnboardingAssets\\Audio\\Starstruck acapella.wav",
                stemPaths.AcapellaPath);
            Assert.EndsWith(
                "OnboardingAssets\\Audio\\Starstruck INST.wav",
                stemPaths.InstrumentalPath);
        }

        [Fact]
        public void Stage1DemoUsesDedicatedStarstruckStemPaths() {
            Assert.EndsWith(
                "OnboardingAssets\\Audio\\Starstruck acapella.wav",
                HelloLuluAssetLocator.GetStarstruckAcapellaPath());
            Assert.EndsWith(
                "OnboardingAssets\\Audio\\Starstruck INST.wav",
                HelloLuluAssetLocator.GetStarstruckInstrumentalPath());
        }
    }
}
