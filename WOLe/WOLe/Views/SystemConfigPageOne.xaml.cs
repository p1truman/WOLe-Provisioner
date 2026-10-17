using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using System.Collections.Generic;
using WOLe.Provisioner.Models;
using WOLe.Provisioner.Services;

namespace WOLe.Provisioner.Views
{
    public sealed partial class SystemConfigPageOne : Page, IWizardPage
    {
        public SystemConfigPageOne()
        {
            InitializeComponent();

            // Flow marker text
            SetFlowSubtitleText();

            // Subscribe to the provisioning control's events.
            // When the user clicks Optimise and a static IP is successfully applied,
            // forward the values into ProvisioningState for the appropriate flow.
            UnifiedProvisioningControl.ProvisionedIpChanged += OnProvisionedIpChanged;
            UnifiedProvisioningControl.ProvisionedMacChanged += OnProvisionedMacChanged;
        }

        private void SetFlowSubtitleText()
        {
            FlowSubtitleText.Inlines.Clear();

            if (App.CurrentMode == WizardMode.FullWoleSetup)
            {
                FlowSubtitleText.Inlines.Add(new Run { Text = "To begin, you'll need to complete the " });
                FlowSubtitleText.Inlines.Add(CreateEmphasizedRun("BIOS Configuration"));
                FlowSubtitleText.Inlines.Add(new Run { Text = " steps and " });
                FlowSubtitleText.Inlines.Add(CreateEmphasizedRun("Network Provisioning"));
                FlowSubtitleText.Inlines.Add(new Run { Text = " below." });
            }
            else
            {
                FlowSubtitleText.Inlines.Add(new Run { Text = "If you've previously attended to the steps below or require launch app mapping reassignment, click " });
                FlowSubtitleText.Inlines.Add(CreateEmphasizedRun("Next"));
                FlowSubtitleText.Inlines.Add(new Run { Text = "." });
            }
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

        private void OnProvisionedIpChanged(string ip)
        {
            var cfg = ProvisioningState.Current;

            if (App.CurrentMode == WizardMode.FullWoleSetup)
            {
                // Step 1 flow — forward IP into PC1 credentials for PcConfigPage
                cfg.Pcs ??= new List<PcConfig>();
                if (cfg.Pcs.Count == 0)
                    cfg.Pcs.Add(new PcConfig());

                cfg.Pcs[0].IpAddress = ip;
            }
            else
            {
                // Step 4 flow — forward IP into ShutdownPcIp for ShutdownPcConfigPage
                cfg.ShutdownPcIp = ip;
            }

            ProvisioningState.Update(cfg);
        }

        private void OnProvisionedMacChanged(string mac)
        {
            // MAC is only relevant in the Step 1 (FullWoleSetup) flow —
            // the enhanced actions installer does not need a MAC address.
            if (App.CurrentMode != WizardMode.FullWoleSetup)
                return;

            var cfg = ProvisioningState.Current;

            cfg.Pcs ??= new List<PcConfig>();
            if (cfg.Pcs.Count == 0)
                cfg.Pcs.Add(new PcConfig());

            cfg.Pcs[0].MacAddress = mac;

            ProvisioningState.Update(cfg);
        }

        public bool ValidateAndSave()
        {
            return true;
        }
    }
}