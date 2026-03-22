#nullable enable
using System;
using System.Linq;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using Xunit;

namespace OpenUtau.Test.App.Views {
    [Collection("MainWindowStartup")]
    public class MainWindowTest {
        [AvaloniaFact]
        public void MainWindowContainsHelloLuluReplayItemInFileMenu() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var fileMenu = window.FindControl<MenuItem>("FileMenuItem");
            var replayItem = window.FindControl<MenuItem>("HelloLuluReplayMenuItem");

            Assert.NotNull(fileMenu);
            Assert.NotNull(replayItem);
            Assert.Equal("Hello LULU! \U0001F49C", replayItem.Header);
        }

        [AvaloniaFact]
        public void MainWindowCentersDialogueHostAndKeepsPortraitWithoutDialogueHeader() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var dialogueHost = window.FindControl<Grid>("HelloLuluDialogueHost");
            var portraitImage = window.FindControl<Image>("HelloLuluPortraitImage");
            var stageProgressBar = window.FindControl<ProgressBar>("HelloLuluStageCardProgressBar");
            var header = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .FirstOrDefault(textBlock => textBlock.Text == "HELLO LULU!");

            Assert.NotNull(dialogueHost);
            Assert.Equal(VerticalAlignment.Center, dialogueHost.VerticalAlignment);
            Assert.NotNull(portraitImage);
            Assert.IsType<Bitmap>(portraitImage.Source);
            Assert.NotNull(stageProgressBar);
            Assert.Null(header);
        }

        [AvaloniaFact]
        public void MainWindowUsesNeutralScrimPurpleWhiteCardAndVisibleChoiceLabels() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var scrim = window.FindControl<Border>("HelloLuluOverlayScrim");
            var card = window.FindControl<Border>("HelloLuluCardBorder");
            var primaryChoiceButton = window.FindControl<Button>("HelloLuluPrimaryChoiceButton");
            var secondaryChoiceButton = window.FindControl<Button>("HelloLuluSecondaryChoiceButton");
            var primaryChoiceButtonText = window.FindControl<TextBlock>("HelloLuluPrimaryChoiceButtonText");
            var secondaryChoiceButtonText = window.FindControl<TextBlock>("HelloLuluSecondaryChoiceButtonText");

            Assert.NotNull(scrim);
            var scrimBrush = Assert.IsAssignableFrom<ISolidColorBrush>(scrim.Background);
            Assert.Equal(0, scrimBrush.Color.R);
            Assert.Equal(0, scrimBrush.Color.G);
            Assert.Equal(0, scrimBrush.Color.B);

            Assert.NotNull(card);
            var cardBrush = Assert.IsAssignableFrom<IGradientBrush>(card.Background);
            Assert.NotEmpty(cardBrush.GradientStops);
            Assert.Equal(Color.Parse("#FFFFFFFF"), cardBrush.GradientStops.First().Color);
            var cardBorderBrush = Assert.IsAssignableFrom<ISolidColorBrush>(card.BorderBrush);
            Assert.Equal(Color.Parse("#FF8A72D8"), cardBorderBrush.Color);

            Assert.NotNull(primaryChoiceButton);
            Assert.True(primaryChoiceButton.MinHeight >= 38);
            Assert.NotNull(primaryChoiceButtonText);
            var primaryForeground = Assert.IsAssignableFrom<ISolidColorBrush>(primaryChoiceButtonText.Foreground);
            Assert.Equal("Yes, please!", primaryChoiceButtonText.Text);
            Assert.Equal(Color.Parse("#FFFFFFFF"), primaryForeground.Color);

            Assert.NotNull(secondaryChoiceButton);
            Assert.True(secondaryChoiceButton.MinHeight >= 38);
            Assert.NotNull(secondaryChoiceButtonText);
            var secondaryForeground = Assert.IsAssignableFrom<ISolidColorBrush>(secondaryChoiceButtonText.Foreground);
            Assert.Equal("Maybe later!", secondaryChoiceButtonText.Text);
            Assert.Equal(Color.Parse("#FF20162A"), secondaryForeground.Color);
        }

        [AvaloniaFact]
        public void MainWindowHidesPortraitOnUploadFormOnly() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var viewModel = Assert.IsType<MainWindowViewModel>(window.DataContext);
            var portraitImage = window.FindControl<Image>("HelloLuluPortraitImage");
            Assert.NotNull(portraitImage);

            viewModel.HelloLuluOnboarding.Start(replay: false, pendingSession: null);
            Assert.True(portraitImage.IsVisible);

            while (viewModel.HelloLuluOnboarding.IsRevealing) {
                viewModel.HelloLuluOnboarding.RevealNextCharacter();
            }
            viewModel.HelloLuluOnboarding.Advance();
            while (viewModel.HelloLuluOnboarding.IsRevealing) {
                viewModel.HelloLuluOnboarding.RevealNextCharacter();
            }
            viewModel.HelloLuluOnboarding.Advance();
            while (viewModel.HelloLuluOnboarding.IsRevealing) {
                viewModel.HelloLuluOnboarding.RevealNextCharacter();
            }
            viewModel.HelloLuluOnboarding.Advance();
            while (viewModel.HelloLuluOnboarding.IsRevealing) {
                viewModel.HelloLuluOnboarding.RevealNextCharacter();
            }
            viewModel.HelloLuluOnboarding.ChoosePrimary();

            Assert.False(portraitImage.IsVisible);
        }

        [AvaloniaFact]
        public void MainWindowOmitsLegacyWizardMenuAndWelcomePrompt() {
            var window = (MainWindow?)Activator.CreateInstance(
                typeof(MainWindow),
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                args: new object[] { false },
                culture: null);

            Assert.NotNull(window);
            var legacyToolsItem = window.GetLogicalDescendants()
                .OfType<MenuItem>()
                .FirstOrDefault(item => string.Equals(item.Header as string, "Personal Singer Setup...", StringComparison.Ordinal));
            var legacyWelcomeTitle = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .FirstOrDefault(textBlock => textBlock.Text == "Start with LULU or build your own singer");
            var buttonLabels = window.GetVisualDescendants()
                .OfType<Button>()
                .Select(button => button.Content as string)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToArray();

            Assert.Null(legacyToolsItem);
            Assert.Null(legacyWelcomeTitle);
            Assert.DoesNotContain("Use LULU Now", buttonLabels);
            Assert.DoesNotContain("Build My Own Singer", buttonLabels);
            Assert.DoesNotContain("Resume Setup", buttonLabels);
        }
    }
}
