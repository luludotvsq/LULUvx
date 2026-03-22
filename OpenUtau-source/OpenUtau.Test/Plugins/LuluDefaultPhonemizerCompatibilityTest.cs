using OpenUtau.Api;
using Xunit;
using Xunit.Abstractions;

namespace OpenUtau.Plugins {
    public class LuluDefaultPhonemizerCompatibilityTest : PhonemizerTestBase {
        public LuluDefaultPhonemizerCompatibilityTest(ITestOutputHelper output) : base(output) { }

        protected override Phonemizer CreatePhonemizer() {
            return new global::LULUvx.Core.DefaultPhonemizer();
        }

        [Fact]
        public void CompatibilityAliasUsesEnglishXSampaBehavior() {
            SameAltsTonesColorsTest(
                "en_delta0",
                new[] { "my", "test" },
                new[] { "- maI", "aI t", "tE", "E st-" },
                "",
                "C4",
                "");
        }
    }
}
