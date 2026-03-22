#nullable enable
using System;
using System.IO;
using OpenUtau.Core.Rvc;
using Xunit;

namespace OpenUtau.Test.Core.Rvc {
    public class RvcRuntimeCompatibilityTest : IDisposable {
        readonly string tempRoot;

        public RvcRuntimeCompatibilityTest() {
            tempRoot = Path.Combine(Path.GetTempPath(), "luluvx-rvc-runtime-compat-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [Fact]
        public void NormalizeRuntimePatchesCudaFeatureExtractionToFloat32() {
            var scriptPath = Path.Combine(tempRoot, "extract_feature_print.py");
            File.WriteAllText(scriptPath, string.Join("\n", new[] {
                "model = models[0]",
                "model = model.to(device)",
                "if device not in [\"mps\", \"cpu\"]:",
                "    model = model.half()",
                "inputs = {",
                "    \"source\": feats.half().to(device)",
                "    if device not in [\"mps\", \"cpu\"]",
                "    else feats.to(device),",
                "}",
            }));

            RvcRuntimeCompatibility.NormalizeRuntime(tempRoot);

            var updatedText = File.ReadAllText(scriptPath);
            Assert.DoesNotContain("model = model.half()", updatedText);
            Assert.Contains("model = model.float()", updatedText);
            Assert.Contains("\"source\": feats.float().to(device),", updatedText);
        }

        public void Dispose() {
            if (Directory.Exists(tempRoot)) {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
