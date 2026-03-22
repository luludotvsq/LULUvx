using System.Collections.Generic;
using System.IO;

namespace OpenUtau.Core.Util {
    public static class ProductIdentity {
        public const string ProductName = "LULUvx";
        public const string LegacyProductName = "OpenUtau";

        static readonly string[] migratedDirectories = new[] {
            "Backups",
            "Dependencies",
            "Dictionaries",
            "Plugins",
            "Resamplers",
            "Singers",
            Path.Combine("Content", "Singers"),
            "Templates",
            "Themes",
            "Wavtools",
        };

        static readonly string[] migratedFiles = new[] {
            "notepresets.json",
            "prefs.json",
        };

        public static string GetMacDataPath(string userHome) =>
            Path.Combine(userHome, "Library", ProductName);

        public static string GetLegacyMacDataPath(string userHome) =>
            Path.Combine(userHome, "Library", LegacyProductName);

        public static string GetMacCachePath(string userHome) =>
            Path.Combine(userHome, "Library", "Caches", ProductName);

        public static string GetLegacyMacCachePath(string userHome) =>
            Path.Combine(userHome, "Library", "Caches", LegacyProductName);

        public static string GetLinuxDataPath(string dataHome) =>
            Path.Combine(dataHome, ProductName);

        public static string GetLegacyLinuxDataPath(string dataHome) =>
            Path.Combine(dataHome, LegacyProductName);

        public static string GetLinuxCachePath(string cacheHome) =>
            Path.Combine(cacheHome, ProductName);

        public static string GetLegacyLinuxCachePath(string cacheHome) =>
            Path.Combine(cacheHome, LegacyProductName);

        public static string GetWindowsDataPath(string localAppData) =>
            Path.Combine(localAppData, ProductName);

        public static string GetLegacyWindowsDataPath(string documentsPath) =>
            Path.Combine(documentsPath, LegacyProductName);

        public static IReadOnlyList<string> GetMigratedDirectories() => migratedDirectories;

        public static IReadOnlyList<string> GetMigratedFiles() => migratedFiles;
    }
}
