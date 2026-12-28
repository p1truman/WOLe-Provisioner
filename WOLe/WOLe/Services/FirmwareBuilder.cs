using WOLe.Provisioner.Models;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace WOLe.Provisioner.Services
{
    public class FirmwareBuilder
    {
        public string BuildFirmware(ProvisioningConfig config)
        {
            var settings = DeviceConfigurationBuilder.Build(config);
            var templatePath = Path.Combine(AppContext.BaseDirectory, "Firmware", "template.ino");
            if (!File.Exists(templatePath))
                throw new FileNotFoundException("Firmware template not found", templatePath);

            var template = File.ReadAllText(templatePath, Encoding.UTF8);
            template = template.Replace("{{WIFI_SSID}}", Escape(settings.WifiSsid));
            template = template.Replace("{{WIFI_PASSWORD}}", Escape(settings.WifiPassword));
            template = template.Replace("{{APP_KEY}}", Escape(settings.SinricAppKey));
            template = template.Replace("{{APP_SECRET}}", Escape(settings.SinricAppSecret));
            template = template.Replace("{{SHUTDOWN_SECRET}}", Escape(settings.ActionKey));
            template = template.Replace("{{PC_COUNT}}", settings.Pcs.Count.ToString());

            for (int i = 0; i < 5; i++)
            {
                var pc = i < settings.Pcs.Count ? settings.Pcs[i] : new DevicePcConfiguration();
                template = template.Replace($"{{{{PC{i + 1}_POWER_DEVICE_ID}}}}", pc.PowerDeviceId);
                template = template.Replace($"{{{{PC{i + 1}_MAC}}}}", pc.MacAddress);
                template = template.Replace($"{{{{PC{i + 1}_SHUTDOWN_URL}}}}", pc.ActionUrl);
            }

            var ids = new List<string>();
            var indexes = new List<int>();
            var ons = new List<string>();
            var offs = new List<string>();
            for (int i = 0; i < settings.Pcs.Count; i++)
            {
                foreach (var action in settings.Pcs[i].Actions)
                {
                    ids.Add(action.DeviceId);
                    indexes.Add(i);
                    ons.Add(action.On);
                    offs.Add(action.Off);
                }
            }
            template = template.Replace("{{ENHANCED_DEVICE_COUNT}}", ids.Count.ToString());
            while (ids.Count < 5 * ProvisioningLimits.MaxEnhancedDevicesPerPc)
            {
                ids.Add("");
                indexes.Add(0);
                ons.Add("restart");
                offs.Add("sleep");
            }
            template = template.Replace("{{ENHANCED_DEVICE_IDS}}", BuildQuotedArray(ids));
            template = template.Replace("{{ENHANCED_DEVICE_PC_INDEXES}}", string.Join(", ", indexes));
            template = template.Replace("{{ENHANCED_ACTION_ON}}", BuildQuotedArray(ons));
            template = template.Replace("{{ENHANCED_ACTION_OFF}}", BuildQuotedArray(offs));

            var outDir = Path.Combine(Path.GetTempPath(), "WOL-e", "WOL-e_Firmware");
            Directory.CreateDirectory(outDir);
            var outPath = Path.Combine(outDir, "WOL-e_Firmware.ino");
            File.WriteAllText(outPath, template, Encoding.UTF8);
            return outPath;
        }

        private static string Escape(string value) =>
            (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static string BuildQuotedArray(List<string> values) =>
            string.Join(", ", values.Select(value => $"\"{Escape(value)}\""));
    }
}
