using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUtau.Core.Rvc {
    public static class RvcRuntimeCompatibility {
        static readonly UTF8Encoding utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

        public static void NormalizeRuntime(string runtimeRoot) {
            if (string.IsNullOrWhiteSpace(runtimeRoot) || !Directory.Exists(runtimeRoot)) {
                return;
            }
            NormalizeMyUtils(runtimeRoot);
            NormalizeFeatureExtractionScript(runtimeRoot);
            NormalizeTrainingScript(runtimeRoot);
        }

        static void NormalizeMyUtils(string runtimeRoot) {
            var path = Path.Combine(runtimeRoot, "my_utils.py");
            if (!File.Exists(path)) {
                return;
            }

            var originalText = File.ReadAllText(path);
            var newLine = originalText.Contains("\r\n") ? "\r\n" : "\n";
            var updatedText = originalText;
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^        conn = sqlite3\.connect\('TEMP/db:cachedb\?mode=memory&cache=shared', check_same_thread=False\)\r?\n",
                $"        conn = None{newLine}");
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^        cursor = conn\.cursor\(\)\r?\n",
                string.Empty);
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^        cursor\.execute\(""SELECT Quefrency, Timbre, DoFormant FROM formant_data""\)\r?\n",
                string.Empty);
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^        Quefrency, Timbre, DoFormant = cursor\.fetchone\(\)\r?\n",
                string.Empty);
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^    conn\.close\(\)\r?\n",
                $"    if conn is not None:{newLine}        conn.close(){newLine}");

            if (updatedText != originalText) {
                File.WriteAllText(path, updatedText, utf8NoBom);
            }
        }

        static void NormalizeTrainingScript(string runtimeRoot) {
            var path = Path.Combine(runtimeRoot, "train_nsf_sim_cache_sid_load_pretrain.py");
            if (!File.Exists(path)) {
                return;
            }

            var originalText = File.ReadAllText(path);
            var newLine = originalText.Contains("\r\n") ? "\r\n" : "\n";
            var updatedText = originalText;
            updatedText = updatedText.Replace(
                "conn = sqlite3.connect('TEMP/db:cachedb?mode=memory&cache=shared', check_same_thread=False)",
                "conn = sqlite3.connect(\":memory:\", check_same_thread=False)");
            if (!updatedText.Contains("CREATE TABLE IF NOT EXISTS stop_train", System.StringComparison.Ordinal)) {
                updatedText = updatedText.Replace(
                    "cursor = conn.cursor()",
                    $"cursor = conn.cursor(){newLine}    cursor.execute(\"CREATE TABLE IF NOT EXISTS stop_train (stop INTEGER)\")");
            }

            if (updatedText != originalText) {
                File.WriteAllText(path, updatedText, utf8NoBom);
            }
        }

        static void NormalizeFeatureExtractionScript(string runtimeRoot) {
            var path = Path.Combine(runtimeRoot, "extract_feature_print.py");
            if (!File.Exists(path)) {
                return;
            }

            var originalText = File.ReadAllText(path);
            var newLine = originalText.Contains("\r\n") ? "\r\n" : "\n";
            var updatedText = originalText;
            updatedText = updatedText.Replace(
                $"if device not in [\"mps\", \"cpu\"]:{newLine}    model = model.half(){newLine}",
                $"model = model.float(){newLine}");
            updatedText = updatedText.Replace(
                $"\"source\": feats.half().to(device){newLine}                    if device not in [\"mps\", \"cpu\"]{newLine}                    else feats.to(device),",
                "\"source\": feats.float().to(device),");
            updatedText = Regex.Replace(
                updatedText,
                @"(?m)^if device not in \[""mps"", ""cpu""\]:\r?\n\s+model = model\.half\(\)\r?\n",
                $"model = model.float(){newLine}");
            updatedText = Regex.Replace(
                updatedText,
                @"""source"": feats\.half\(\)\.to\(device\)\s*if device not in \[""mps"", ""cpu""\]\s*else feats\.to\(device\),",
                @"""source"": feats.float().to(device),");

            if (updatedText != originalText) {
                File.WriteAllText(path, updatedText, utf8NoBom);
            }
        }
    }
}
