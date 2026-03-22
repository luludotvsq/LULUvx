using System;
using System.Threading.Tasks;
using Avalonia.Media;
using OpenUtau.Core;
using OpenUtau.Core.Util;
using ReactiveUI.Fody.Helpers;

namespace OpenUtau.App.ViewModels {
    public class UpdaterViewModel : ViewModelBase {
        public string AppVersion => $"v{System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version}";
        public bool IsDarkMode => ThemeManager.IsDarkMode;
        [Reactive] public string UpdaterStatus { get; set; }
        [Reactive] public bool UpdateAvailable { get; set; }
        [Reactive] public FontWeight UpdateButtonFontWeight { get; set; }
        public Action? CloseApplication { get; set; }

        public UpdaterViewModel() {
            UpdaterStatus = string.Empty;
            UpdateAvailable = false;
            UpdateButtonFontWeight = FontWeight.Normal;
            Init();
        }

        public static Task<object?> NewUpdaterAsync() {
            return Task.FromResult<object?>(null);
        }

        async void Init() {
            await Task.CompletedTask;
            UpdaterStatus = ThemeManager.GetString("updater.status.notconfigured");
            UpdateAvailable = false;
            UpdateButtonFontWeight = FontWeight.Normal;
        }

        public void OnGithub() {
            try {
                OS.OpenFolder(PathManager.Inst.LogsPath);
            } catch (Exception e) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
            }
        }

        public async void OnUpdate() {
            await Task.CompletedTask;
            UpdaterStatus = ThemeManager.GetString("updater.status.notconfigured");
        }

        public void OnClosing() {
        }
    }
}
