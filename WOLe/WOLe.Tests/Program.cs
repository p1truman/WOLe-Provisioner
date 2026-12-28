using System;
using System.IO;
using System.Text.Json;
using WOLe.Provisioner.Models;
using WOLe.Provisioner.Services;

var input = new ProvisioningConfig
{
    WifiSsid = "test-network",
    WifiPassword = "test-password",
    SinricAppKey = "test-app-key",
    SinricAppSecret = "test-app-secret",
    ShutdownSecret = new string('a', 64),
    GlobalActionOn = "lock",
    ShutdownPcIp = "192.0.2.1",
    ShutdownPcPort = 5050,
    Pcs =
    {
        new PcConfig
        {
            PowerDeviceId = "power1", MacAddress = "01:23:45:67:89:ab",
            EnhancedDevices =
            {
                new EnhancedDeviceConfig { DeviceId = "first", ActionOff = "mute" },
                new EnhancedDeviceConfig { DeviceId = "" },
                new EnhancedDeviceConfig { DeviceId = "second" }
            }
        },
        new PcConfig
        {
            PowerDeviceId = "power2", IpAddress = "192.0.2.2", Port = 5051,
            ActionDeviceId = "legacy", ActionOn = "restart"
        }
    }
};

var settings = DeviceConfigurationBuilder.Build(input);
Check(settings.Version == 1 && settings.Pcs.Count == 2, "version and PC count");
Check(settings.Pcs[0].ActionUrl == "http://192.0.2.1:5050", "shutdown-only fallback");
Check(settings.Pcs[1].ActionUrl == "http://192.0.2.2:5051", "per-PC action URL");
Check(settings.Pcs[0].Actions.Count == 2, "empty enhanced ID skipped");
Check(settings.Pcs[0].Actions[0].On == "lock" && settings.Pcs[0].Actions[0].Off == "mute",
    "action fallback precedence");
Check(settings.Pcs[0].Actions[1].Off == "sleep", "default action");
Check(settings.Pcs[1].Actions[0].DeviceId == "legacy" &&
      settings.Pcs[1].Actions[0].On == "restart", "legacy enhanced action");
Check(input.Pcs[1].EnhancedDevices.Count == 0, "input is not modified");
Check(!JsonSerializer.Serialize(settings).Contains("LaunchApp1Path"), "PC-only paths excluded");

var limitsInput = new ProvisioningConfig();
for (int i = 0; i < 6; i++)
{
    var pc = new PcConfig();
    for (int j = 0; j < 5; j++)
        pc.EnhancedDevices.Add(new EnhancedDeviceConfig { DeviceId = $"device-{i}-{j}" });
    limitsInput.Pcs.Add(pc);
}
var limited = DeviceConfigurationBuilder.Build(limitsInput);
Check(limited.Pcs.Count == 5 && limited.Pcs[4].Actions.Count == 4, "device limits");

string sketch = new FirmwareBuilder().BuildFirmware(input);
try
{
    string firmware = File.ReadAllText(sketch);
    Check(!firmware.Contains("{{"), "all template placeholders replaced");
    Check(firmware.Contains("int PC_COUNT = 2;") &&
          firmware.Contains("int ENHANCED_DEVICE_COUNT = 3;"), "firmware device counts");
    Check(firmware.Contains("\"first\", \"second\", \"legacy\""), "firmware action ordering");
}
finally
{
    File.Delete(sketch);
}
Console.WriteLine("Device configuration checks passed.");

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
