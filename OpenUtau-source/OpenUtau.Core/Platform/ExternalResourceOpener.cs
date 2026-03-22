using System;

namespace OpenUtau.Core.Platform {
    public interface IExternalResourceOpener {
        void OpenFolder(string path);
        void RevealFile(string path);
        void OpenWeb(string url);
    }

    public sealed class SystemExternalResourceOpener : IExternalResourceOpener {
        public void OpenFolder(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                throw new ArgumentException("A folder path is required.", nameof(path));
            }
            OS.OpenFolder(path);
        }

        public void RevealFile(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                throw new ArgumentException("A file path is required.", nameof(path));
            }
            OS.GotoFile(path);
        }

        public void OpenWeb(string url) {
            if (string.IsNullOrWhiteSpace(url)) {
                throw new ArgumentException("A web address is required.", nameof(url));
            }
            OS.OpenWeb(url);
        }
    }
}
