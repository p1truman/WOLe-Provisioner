using WOLe.Provisioner.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using System;
using System.IO;
using System.Security.Cryptography;
using Windows.Storage;
using Windows.Storage.Pickers;
using WOLe.Provisioner.Services;

namespace WOLe.Provisioner.Views
{
    public sealed partial class ShutdownSecretPage : Page, IWizardPage
    {
        public ShutdownSecretPage()
        {
            InitializeComponent();

            var cfg = ProvisioningState.Current;

            if (App.CurrentMode != WizardMode.ShutdownOnly)
            {
                HeaderText.Text = "WOL-e Device Secret";
                SetDescriptionDeviceMode();
                ImportSecretButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                HeaderText.Text = "Enhanced Actions Secret";
                SetDescriptionShutdownOnlyMode();
                GenerateSecretButton.Visibility = Visibility.Collapsed;
                ExportSecretButton.Visibility = Visibility.Collapsed;
            }

            SecretBox.Text = cfg.ShutdownSecret ?? "";
        }

        private void SetDescriptionDeviceMode()
        {
            DescriptionText.Inlines.Clear();

            DescriptionText.Inlines.Add(new Run { Text = "Generate a " });
            DescriptionText.Inlines.Add(CreateEmphasizedRun("Secret Key"));
            DescriptionText.Inlines.Add(new Run { Text = " for action authentication. Save it securely: you will need it when setting up other PCs. If you change it after setup, update the WOL-e device and every ActionsServer." });
        }

        private void SetDescriptionShutdownOnlyMode()
        {
            DescriptionText.Inlines.Clear();

            DescriptionText.Inlines.Add(new Run { Text = "Enter the" });
            DescriptionText.Inlines.Add(CreateEmphasizedRun(" Secret Key"));
            DescriptionText.Inlines.Add(new Run { Text = " that was assigned during WOL-e device setup." });

        }

        private Run CreateEmphasizedRun(string text)
        {
            return new Run
            {
                Text = text,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["ConfigHeaderBrush"]
            };
        }

        private void GenerateSecretButton_Click(object sender, RoutedEventArgs e)
        {
            SecretBox.Text = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        }

        private async void ExportSecretButton_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Visibility = Visibility.Collapsed;
            TransferStatusText.Visibility = Visibility.Collapsed;
            if (!ActionKeyFile.TryNormalize(SecretBox.Text, out string key))
            {
                ShowError("Generate or enter a valid 64-character key before exporting.");
                return;
            }
            try
            {
                var warning = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = "Export unencrypted key?",
                    Content = "Anyone with this file can use your action key. Transfer it privately and delete the file when no longer needed.",
                    PrimaryButtonText = "Export",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close
                };
                if (await warning.ShowAsync() != ContentDialogResult.Primary) return;
                var picker = new FileSavePicker
                {
                    SuggestedFileName = "WOL-e-action-key",
                    DefaultFileExtension = ".wolekey"
                };
                picker.FileTypeChoices.Add("WOL-e action key", new[] { ".wolekey" });
                InitializePicker(picker);
                StorageFile? file = await picker.PickSaveFileAsync();
                if (file == null) return;
                await FileIO.WriteTextAsync(file, key, Windows.Storage.Streams.UnicodeEncoding.Utf8);
                ShowTransferStatus("Key exported unencrypted. Select Next to save this key for setup. Transfer the file privately and delete it when no longer needed.");
            }
            catch (Exception ex)
            {
                ShowError($"Could not export the key: {ex.Message} Check the chosen location for an incomplete unencrypted file.");
            }
        }

        private async void ImportSecretButton_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Visibility = Visibility.Collapsed;
            TransferStatusText.Visibility = Visibility.Collapsed;
            try
            {
                var picker = new FileOpenPicker();
                picker.FileTypeFilter.Add(".wolekey");
                InitializePicker(picker);
                StorageFile? file = await picker.PickSingleFileAsync();
                if (file == null) return;
                using var stream = await file.OpenStreamForReadAsync();
                string key = ActionKeyFile.Read(stream);
                SecretBox.Text = key;
                ShowTransferStatus("Key imported. Select Next to save it. Delete the unencrypted transfer file when no longer needed.");
            }
            catch (Exception ex)
            {
                ShowError($"Could not import the key: {ex.Message}");
            }
        }

        private static void InitializePicker(object picker)
        {
            if (App.MainWindow == null)
                throw new InvalidOperationException("The application window is not available.");
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
            if (hwnd == IntPtr.Zero)
                throw new InvalidOperationException("The application window is not available.");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void ShowTransferStatus(string message)
        {
            TransferStatusText.Text = message;
            TransferStatusText.Visibility = Visibility.Visible;
        }

        public bool ValidateAndSave()
        {
            // Hide previous errors
            ErrorText.Visibility = Visibility.Collapsed;

            // Validation: Secret is required
            if (!ActionKeyFile.TryNormalize(SecretBox.Text, out string secret))
            {
                ErrorText.Text = "Enter the 64-character key generated during WOL-e setup.";
                ErrorText.Visibility = Visibility.Visible;
                return false;
            }

            // Save
            var cfg = ProvisioningState.Current;
            cfg.ShutdownSecret = secret;
            ProvisioningState.Update(cfg);

            return true;
        }

    }
}