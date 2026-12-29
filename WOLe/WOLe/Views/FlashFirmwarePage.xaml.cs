using WOLe.Provisioner.Models;
using WOLe.Provisioner.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;

namespace WOLe.Provisioner.Views
{
    public sealed partial class FlashFirmwarePage : Page, IWizardPage
    {
        private readonly FirmwareBuilder _builder = new();
        private readonly FlashService _flasher = new();
        private readonly IProgress<string> _progress;
        private readonly Timer _portTimer;
        private bool _provisioned;

        public FlashFirmwarePage()
        {
            InitializeComponent();
            ProvisioningState.Ensure();
            _progress = new Progress<string>(message =>
                DispatcherQueue.TryEnqueue(() => Log(message)));
            _portTimer = new Timer(_ => DispatcherQueue.TryEnqueue(LoadPorts), null, 300, 1000);
            Unloaded += (_, _) => _portTimer.Dispose();
        }

        private void LoadPorts()
        {
            var ports = SerialPort.GetPortNames();
            var existing = PortCombo.Items.Select(i => i.ToString()).ToArray();
            if (ports.SequenceEqual(existing)) return;
            string? selected = PortCombo.SelectedItem as string;
            PortCombo.Items.Clear();
            foreach (string port in ports) PortCombo.Items.Add(port);
            if (selected != null && ports.Contains(selected))
                PortCombo.SelectedItem = selected;
            else if (ports.Length > 0)
                PortCombo.SelectedIndex = 0;
            PortCombo.PlaceholderText = ports.Length == 0 ? "No COM ports detected" : "Select a COM port";
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadPorts();

        private void SetBusy(bool busy)
        {
            FlashButton.IsEnabled = !busy;
            ProvisionButton.IsEnabled = !busy;
            RefreshButton.IsEnabled = !busy;
            PortCombo.IsEnabled = !busy;
            Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            Progress.IsIndeterminate = busy;
        }

        private async void FlashButton_Click(object sender, RoutedEventArgs e)
        {
            _provisioned = false;
            ErrorText.Visibility = Visibility.Collapsed;
            if (PortCombo.SelectedItem is not string port)
            {
                ShowError("Select the WOL-e COM port.");
                return;
            }

            SetBusy(true);
            string? sketchPath = null;
            try
            {
                Log("Preparing generic development firmware...");
                sketchPath = _builder.BuildFirmware();
                await _flasher.FlashAsync(sketchPath, port, _progress);
                Log("Firmware flashed. Send settings to finish setup.");
            }
            catch (Exception ex)
            {
                ShowError($"Firmware flashing failed: {ex.Message}");
            }
            finally
            {
                if (sketchPath != null)
                {
                    try
                    {
                        File.Delete(sketchPath);
                        string? sketchDirectory = Path.GetDirectoryName(sketchPath);
                        if (sketchDirectory != null)
                        {
                            Directory.Delete(sketchDirectory);
                            string? temporaryDirectory = Path.GetDirectoryName(sketchDirectory);
                            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory);
                        }
                    }
                    catch (IOException ex) { Log($"Could not remove temporary sketch: {ex.Message}"); }
                    catch (UnauthorizedAccessException ex) { Log($"Could not remove temporary sketch: {ex.Message}"); }
                }
                SetBusy(false);
            }
        }

        private async void ProvisionButton_Click(object sender, RoutedEventArgs e)
        {
            _provisioned = false;
            ErrorText.Visibility = Visibility.Collapsed;
            if (PortCombo.SelectedItem is not string port)
            {
                ShowError("Select the WOL-e COM port.");
                return;
            }
            var config = ProvisioningState.Current;
            if (string.IsNullOrWhiteSpace(config.WifiSsid) ||
                string.IsNullOrWhiteSpace(config.WifiPassword) ||
                string.IsNullOrWhiteSpace(config.SinricAppKey) ||
                string.IsNullOrWhiteSpace(config.SinricAppSecret) ||
                string.IsNullOrWhiteSpace(config.ShutdownSecret) ||
                config.Pcs == null || config.Pcs.Count == 0)
            {
                ShowError("Complete the device settings before provisioning.");
                return;
            }

            SetBusy(true);
            try
            {
                Log("Sending settings over USB...");
                await DeviceProvisioningService.ProvisionAsync(port, DeviceConfigurationBuilder.Build(config));
                _provisioned = true;
                Log("Settings saved. WOL-e is restarting.");
            }
            catch (Exception ex)
            {
                ShowError($"USB provisioning failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void Log(string message)
        {
            LogTextBox.Text += message + Environment.NewLine;
            LogScroll?.ChangeView(null, double.MaxValue, null);
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        public bool ValidateAndSave()
        {
            if (_provisioned) return true;
            ShowError("Send the settings to WOL-e before continuing.");
            return false;
        }
    }
}
