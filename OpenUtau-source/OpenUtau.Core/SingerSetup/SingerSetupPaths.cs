using System.IO;
using OpenUtau.Core.Platform;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.SingerSetup {
    public interface ISingerInstallLocationProvider {
        string InstalledSingerRoot { get; }
        string GetBundledSingerPath(string singerId);
    }

    public sealed class PathManagerSingerInstallLocationProvider : ISingerInstallLocationProvider {
        public string InstalledSingerRoot => PathManager.Inst.SingersInstallPath;

        public string GetBundledSingerPath(string singerId) {
            return PathManager.Inst.GetBundledSingerPath(singerId);
        }
    }

    public interface ISingerSetupPaths {
        string SetupDataRoot { get; }
        string InstalledSingerRoot { get; }
        string GetBundledSingerPath(string singerId);
    }

    public sealed class SingerSetupPaths : ISingerSetupPaths {
        readonly IProductEnvironment environment;
        readonly ISingerInstallLocationProvider installLocationProvider;

        public SingerSetupPaths(
            IProductEnvironment? environment = null,
            ISingerInstallLocationProvider? installLocationProvider = null) {
            this.environment = environment ?? new DefaultProductEnvironment();
            this.installLocationProvider = installLocationProvider ?? new PathManagerSingerInstallLocationProvider();
        }

        public string SetupDataRoot => Path.Combine(environment.DataPath, "SingerSetup");
        public string InstalledSingerRoot => installLocationProvider.InstalledSingerRoot;

        public string GetBundledSingerPath(string singerId) {
            return installLocationProvider.GetBundledSingerPath(singerId);
        }
    }
}
