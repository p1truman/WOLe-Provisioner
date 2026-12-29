using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.IO;
using System.Text.Json;
using WOLe.Provisioner.Services;
using WOLe.Provisioner.Models;

namespace WOLe.Provisioner
{
    public partial class App : Application
    {
        public static WizardMode CurrentMode { get; set; } = WizardMode.FullWoleSetup;

        public App()
        {
            this.InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                ProvisioningState.Ensure();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is JsonException || ex is InvalidOperationException)
            {
                var errorWindow = new Window
                {
                    Title = "WOL-e settings error",
                    Content = new TextBlock
                    {
                        Text = "WOL-e could not load or save its settings. The existing settings were not overwritten.\n\n" +
                               ex.Message + "\n\nUse the Windows account that saved the settings and check file access.",
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(24)
                    }
                };
                m_window = errorWindow;
                errorWindow.Activate();
                return;
            }
            var window = new MainWindow();
            MainWindow = window;
            m_window = window;
            window.Activate();
        }

        public static Window? MainWindow { get; private set; }

        private Window? m_window;
    }
}
