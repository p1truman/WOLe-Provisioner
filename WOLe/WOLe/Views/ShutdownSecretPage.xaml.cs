using WOLe.Provisioner.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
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
            }

            SecretBox.Text = cfg.ShutdownSecret ?? "";
        }

        private void SetDescriptionDeviceMode()
        {
            DescriptionText.Inlines.Clear();

            DescriptionText.Inlines.Add(new Run { Text = "Enter a " });
            DescriptionText.Inlines.Add(CreateEmphasizedRun("Secret Key"));
            DescriptionText.Inlines.Add(new Run { Text = " your WOL-e device will use for action authentication." });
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

        public bool ValidateAndSave()
        {
            // Hide previous errors
            ErrorText.Visibility = Visibility.Collapsed;

            // Validation: Secret is required
            if (string.IsNullOrWhiteSpace(SecretBox.Text))
            {
                ErrorText.Text = "You must enter your shutdown secret to continue.";
                ErrorText.Visibility = Visibility.Visible;
                return false;
            }

            // Save
            var cfg = ProvisioningState.Current;
            cfg.ShutdownSecret = SecretBox.Text.Trim();
            ProvisioningState.Update(cfg);

            return true;
        }
    }
}