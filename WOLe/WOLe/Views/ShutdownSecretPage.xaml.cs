using WOLe.Provisioner.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using System;
using System.Security.Cryptography;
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
            }
            else
            {
                HeaderText.Text = "Enhanced Actions Secret";
                SetDescriptionShutdownOnlyMode();
                GenerateSecretButton.Visibility = Visibility.Collapsed;
            }

            SecretBox.Text = cfg.ShutdownSecret ?? "";
        }

        private void SetDescriptionDeviceMode()
        {
            DescriptionText.Inlines.Clear();

            DescriptionText.Inlines.Add(new Run { Text = "Generate a " });
            DescriptionText.Inlines.Add(CreateEmphasizedRun("Secret Key"));
            DescriptionText.Inlines.Add(new Run { Text = " for action authentication. Save it securely: you will need it when setting up other PCs." });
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

        public bool ValidateAndSave()
        {
            // Hide previous errors
            ErrorText.Visibility = Visibility.Collapsed;

            // Validation: Secret is required
            string secret = SecretBox.Text.Trim().ToLowerInvariant();
            if (secret.Length != 64 || !IsHex(secret))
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

        private static bool IsHex(string value)
        {
            foreach (char c in value)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            return true;
        }
    }
}