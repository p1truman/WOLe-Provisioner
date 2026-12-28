using System;
using System.Collections.Generic;
using System.Linq;
using WOLe.Provisioner.Models;

namespace WOLe.Provisioner.Services
{
    public sealed class DeviceConfiguration
    {
        public int Version { get; init; } = 1;
        public string WifiSsid { get; init; } = "";
        public string WifiPassword { get; init; } = "";
        public string SinricAppKey { get; init; } = "";
        public string SinricAppSecret { get; init; } = "";
        public string ActionKey { get; init; } = "";
        public List<DevicePcConfiguration> Pcs { get; init; } = new();
    }

    public sealed class DevicePcConfiguration
    {
        public string PowerDeviceId { get; init; } = "";
        public string MacAddress { get; init; } = "";
        public string ActionUrl { get; init; } = "";
        public List<DeviceActionConfiguration> Actions { get; init; } = new();
    }

    public sealed class DeviceActionConfiguration
    {
        public string DeviceId { get; init; } = "";
        public string On { get; init; } = "";
        public string Off { get; init; } = "";
    }

    public static class DeviceConfigurationBuilder
    {
        public static DeviceConfiguration Build(ProvisioningConfig config)
        {
            ArgumentNullException.ThrowIfNull(config);
            var result = new DeviceConfiguration
            {
                WifiSsid = config.WifiSsid ?? "",
                WifiPassword = config.WifiPassword ?? "",
                SinricAppKey = config.SinricAppKey ?? "",
                SinricAppSecret = config.SinricAppSecret ?? "",
                ActionKey = config.ShutdownSecret ?? ""
            };

            var pcs = config.Pcs ?? new List<PcConfig>();
            foreach (var pc in pcs.Take(5))
            {
                var current = pc ?? new PcConfig();
                string url = !string.IsNullOrWhiteSpace(current.IpAddress) && current.Port > 0
                    ? $"http://{current.IpAddress}:{current.Port}"
                    : "";
                if (result.Pcs.Count == 0 && url.Length == 0 &&
                    !string.IsNullOrWhiteSpace(config.ShutdownPcIp) && (config.ShutdownPcPort ?? 0) > 0)
                    url = $"http://{config.ShutdownPcIp}:{config.ShutdownPcPort}";

                var target = new DevicePcConfiguration
                {
                    PowerDeviceId = current.PowerDeviceId ?? "",
                    MacAddress = current.MacAddress ?? "",
                    ActionUrl = url
                };
                var enhanced = current.EnhancedDevices ?? new List<EnhancedDeviceConfig>();
                if (enhanced.Count == 0 && !string.IsNullOrWhiteSpace(current.ActionDeviceId))
                    enhanced = new List<EnhancedDeviceConfig> { new()
                    {
                        DeviceId = current.ActionDeviceId,
                        ActionOn = current.ActionOn,
                        ActionOff = current.ActionOff
                    } };
                foreach (var item in enhanced)
                {
                    if (target.Actions.Count >= ProvisioningLimits.MaxEnhancedDevicesPerPc) break;
                    if (item == null || string.IsNullOrWhiteSpace(item.DeviceId)) continue;
                    target.Actions.Add(new DeviceActionConfiguration
                    {
                        DeviceId = item.DeviceId,
                        On = FirstValue(item.ActionOn, current.ActionOn, config.GlobalActionOn, "restart"),
                        Off = FirstValue(item.ActionOff, current.ActionOff, config.GlobalActionOff, "sleep")
                    });
                }
                result.Pcs.Add(target);
            }
            return result;
        }

        private static string FirstValue(params string[] values) =>
            values.First(value => !string.IsNullOrWhiteSpace(value));
    }
}
