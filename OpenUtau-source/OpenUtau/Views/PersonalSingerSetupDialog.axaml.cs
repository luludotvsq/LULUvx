using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.SingerSetup;

namespace OpenUtau.App.Views {
    public partial class PersonalSingerSetupDialog : Window {
        public SingerSetupChoice ResultChoice { get; private set; }
        public bool StartComposingWithInstalledSinger { get; private set; }
        public string InstalledSingerId => ViewModel.InstalledSingerId;

        PersonalSingerSetupViewModel ViewModel => (PersonalSingerSetupViewModel)DataContext!;

        public PersonalSingerSetupDialog() {
            InitializeComponent();
            DataContext ??= new PersonalSingerSetupViewModel();
            VoiceSampleDropZone.AddHandler(DragDrop.DragOverEvent, OnVoiceSampleDragOver);
            VoiceSampleDropZone.AddHandler(DragDrop.DropEvent, OnVoiceSampleDrop);
            Closing += OnWindowClosing;
        }

        void OnUseLuluNow(object? sender, RoutedEventArgs e) {
            ViewModel.UseLuluNow();
            ResultChoice = SingerSetupChoice.UseLuluNow;
            Close();
        }

        void OnBeginBuild(object? sender, RoutedEventArgs e) {
            ViewModel.BeginBuild();
        }

        void OnResumeLatest(object? sender, RoutedEventArgs e) {
            ViewModel.ResumeLatestSession();
            ResultChoice = SingerSetupChoice.BuildMyOwnSinger;
        }

        void OnBack(object? sender, RoutedEventArgs e) {
            ViewModel.GoBack();
        }

        async void OnBrowseVoiceFile(object? sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFileAboutSinger(
                this,
                "onboarding.build.source.file.title",
                FilePicker.AudioFiles,
                FilePicker.ZIP);
            if (!string.IsNullOrWhiteSpace(path)) {
                ViewModel.VoiceInputPath = path;
            }
        }

        async void OnBrowseVoiceFolder(object? sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFolderAboutSinger(this, "onboarding.build.source.folder.title");
            if (!string.IsNullOrWhiteSpace(path)) {
                ViewModel.VoiceInputPath = path;
            }
        }

        void OnVoiceSampleDragOver(object? sender, DragEventArgs e) {
            e.DragEffects = string.IsNullOrWhiteSpace(GetFirstDroppedPath(e))
                ? DragDropEffects.None
                : DragDropEffects.Copy;
            e.Handled = true;
        }

        void OnVoiceSampleDrop(object? sender, DragEventArgs e) {
            var path = GetFirstDroppedPath(e);
            if (!string.IsNullOrWhiteSpace(path)) {
                ViewModel.VoiceInputPath = path;
            }
        }

        async void OnValidateAndSave(object? sender, RoutedEventArgs e) {
            try {
                ViewModel.ValidateAndSave();
                ResultChoice = SingerSetupChoice.BuildMyOwnSinger;
            } catch (Exception ex) {
                ViewModel.SetValidationFailure(ex.Message);
                await MessageBox.ShowError(this, ex);
            }
        }

        async void OnRunNextStep(object? sender, RoutedEventArgs e) {
            try {
                await ViewModel.RunNextActionAsync();
                ResultChoice = SingerSetupChoice.BuildMyOwnSinger;
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        void OnCancelCurrentWork(object? sender, RoutedEventArgs e) {
            ViewModel.CancelCurrentWork();
        }

        async void OnOpenInstalledSingerFolder(object? sender, RoutedEventArgs e) {
            try {
                ViewModel.OpenInstalledSingerFolder();
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        async void OnOpenRuntimeFolder(object? sender, RoutedEventArgs e) {
            try {
                ViewModel.OpenRuntimeFolder();
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        async void OnOpenDependencyFolder(object? sender, RoutedEventArgs e) {
            try {
                ViewModel.OpenDependencyFolder();
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        async void OnOpenSessionFolder(object? sender, RoutedEventArgs e) {
            try {
                ViewModel.OpenSessionFolder();
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        async void OnRefreshRuntimeStatus(object? sender, RoutedEventArgs e) {
            try {
                await ViewModel.RefreshRuntimeStatusAsync();
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex);
            }
        }

        void OnToggleRuntimeDetails(object? sender, RoutedEventArgs e) {
            ViewModel.ToggleRuntimeDiagnostics();
        }

        void OnStartComposing(object? sender, RoutedEventArgs e) {
            if (!ViewModel.CanStartComposingWithInstalledSinger()) {
                return;
            }
            StartComposingWithInstalledSinger = true;
            ResultChoice = SingerSetupChoice.BuildMyOwnSinger;
            Close();
        }

        void OnCloseWizard(object? sender, RoutedEventArgs e) {
            if (ViewModel.IsWorking) {
                ViewModel.CancelCurrentWork();
                return;
            }
            Close();
        }

        void OnWindowClosing(object? sender, WindowClosingEventArgs e) {
            if (!ViewModel.IsWorking) {
                return;
            }
            ViewModel.CancelCurrentWork();
            e.Cancel = true;
        }

        static string? GetFirstDroppedPath(DragEventArgs e) {
            return e.Data?.GetFiles()
                ?.Where(item => item != null)
                ?.Select(item => item.Path.LocalPath)
                ?.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));
        }
    }
}
