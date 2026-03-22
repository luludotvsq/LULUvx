using System.IO;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.Platform {
    public enum ProductPlatformKind {
        Unknown,
        Windows,
        MacOS,
        Linux,
    }

    public interface IProductEnvironment {
        ProductPlatformKind Platform { get; }
        string RootPath { get; }
        string DataPath { get; }
        string CachePath { get; }
        string DependencyPath { get; }
    }

    public sealed class DefaultProductEnvironment : IProductEnvironment {
        public ProductPlatformKind Platform {
            get {
                if (OS.IsWindows()) {
                    return ProductPlatformKind.Windows;
                }
                if (OS.IsMacOS()) {
                    return ProductPlatformKind.MacOS;
                }
                if (OS.IsLinux()) {
                    return ProductPlatformKind.Linux;
                }
                return ProductPlatformKind.Unknown;
            }
        }

        public string RootPath => PathManager.Inst.RootPath;
        public string DataPath => PathManager.Inst.DataPath;
        public string CachePath => PathManager.Inst.CachePath;
        public string DependencyPath => PathManager.Inst.DependencyPath;
    }
}
