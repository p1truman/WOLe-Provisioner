using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using WOLe.Provisioner.Models;
using WOLe.Provisioner.Services;
using WOLe.Security;

string sampleKey = new string('a', 64);
using (var keyStream = new MemoryStream(Encoding.UTF8.GetBytes("\uFEFF" + sampleKey.ToUpperInvariant() + "\r\n")))
    Check(ActionKeyFile.Read(keyStream) == sampleKey, "import accepts UTF-8 BOM, uppercase and trailing newline");
foreach (string badKey in new[] { "", new string('g', 64), sampleKey + "x", new string('a', 257) })
{
    bool rejected = false;
    try { using var stream = new MemoryStream(Encoding.UTF8.GetBytes(badKey)); ActionKeyFile.Read(stream); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "invalid action key files are rejected");
}
using (var invalidUtf8 = new MemoryStream(new byte[] { 0xff }))
{
    bool rejected = false;
    try { ActionKeyFile.Read(invalidUtf8); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "invalid UTF-8 key files are rejected");
}

string taskUser = @"DOMAIN\A&B";
string taskExe = @"C:\A&B\ActionsServer.exe";
var taskXml = XDocument.Parse(ActionsServerTaskXml.Build(taskUser, taskExe, DateTime.UtcNow));
XNamespace taskNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";
Check(taskXml.Descendants(taskNamespace + "UserId").Single().Value == taskUser &&
      taskXml.Descendants(taskNamespace + "Command").Single().Value == taskExe &&
      taskXml.Descendants(taskNamespace + "RunLevel").Single().Value == "LeastPrivilege",
      "scheduled task escapes paths and uses least privilege");

Check(ProtectedSecrets.Read("legacy-secret") == "legacy-secret", "legacy secrets remain readable");
var emptySettings = ProvisioningState.DeserializeSettings(
    ProvisioningState.SerializeSettings(new ProvisioningConfig { WifiSsid = "ssid" }));
Check(emptySettings.WifiSsid == "ssid" && emptySettings.WifiPassword == "", "empty settings round trip");
try
{
    ProtectedSecrets.Read("dpapi:v1:not-base64!");
    throw new Exception("Invalid protected secret was accepted.");
}
catch (InvalidOperationException) { }
if (OperatingSystem.IsWindows())
{
    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
    {
        string directory = Path.Combine(Path.GetTempPath(), "wole-log-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "secure", "logs", "network.log");
            NetworkOperationLog.WriteAt(path, "TEST", "network output");
            Check(File.ReadAllText(path).Contains("network output"), "protected network log is written");
            for (int i = 0; i < 6; i++)
                NetworkOperationLog.WriteAt(path, "TEST", new string('x', 200000));
            Check(new FileInfo(path).Length <= 1024 * 1024, "network log size limit");

            string unsafeRoot = Path.Combine(directory, "unsafe");
            Directory.CreateDirectory(unsafeRoot);
            bool rejected = false;
            try { NetworkOperationLog.WriteAt(Path.Combine(unsafeRoot, "logs", "network.log"), "TEST", "output"); }
            catch (UnauthorizedAccessException) { rejected = true; }
            Check(rejected, "unprotected pre-existing directory is rejected");
        }
        finally { Directory.Delete(directory, true); }
    }
    string protectedValue = ProtectedSecrets.Protect("test-secret-\u00e9");
    Check(!protectedValue.Contains("test-secret", StringComparison.Ordinal), "secret is protected");
    Check(ProtectedSecrets.Read(protectedValue) == "test-secret-\u00e9", "DPAPI round trip");
    const string legacy = "{\"WifiSsid\":\"ssid\",\"WifiPassword\":\"wifi-password\",\"SinricAppKey\":\"sinric-key\",\"SinricAppSecret\":\"sinric-secret\",\"ShutdownSecret\":\"action-secret\"}";
    var migrated = ProvisioningState.DeserializeSettings(legacy);
    string saved = ProvisioningState.SerializeSettings(migrated);
    Check(!saved.Contains("wifi-password") && !saved.Contains("sinric-key") &&
          !saved.Contains("sinric-secret") && !saved.Contains("action-secret"), "legacy secrets are not written in plaintext");
    var reread = ProvisioningState.DeserializeSettings(saved);
    Check(reread.WifiSsid == "ssid" && reread.WifiPassword == "wifi-password" &&
          reread.SinricAppKey == "sinric-key" && reread.SinricAppSecret == "sinric-secret" &&
          reread.ShutdownSecret == "action-secret", "migrated settings round trip");
}

var input = new ProvisioningConfig
{
    WifiSsid = "test-network \u00e9",
    WifiPassword = "test-\"password\n",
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

string sketch = new FirmwareBuilder().BuildFirmware();
try
{
    string firmware = File.ReadAllText(sketch);
    Check(!firmware.Contains("{{"), "generic firmware has no template placeholders");
    Check(!firmware.Contains(input.WifiPassword) && !firmware.Contains(input.SinricAppSecret) &&
          !firmware.Contains(input.ShutdownSecret), "generic firmware does not contain customer secrets");
}
finally
{
    File.Delete(sketch);
    string directory = Path.GetDirectoryName(sketch)!;
    Directory.Delete(directory);
    Directory.Delete(Path.GetDirectoryName(directory)!);
}
var connection = new FakeConnection();
DeviceProvisioningProtocol.Send(connection, settings);
Check(connection.Completed, "complete provisioning transaction");
var sent = JsonSerializer.Deserialize<DeviceConfiguration>(connection.Json);
Check(sent?.Pcs[1].Actions[0].DeviceId == "legacy" && sent.WifiPassword == input.WifiPassword,
    "USB settings match the device configuration");
Check(sent?.WifiSsid == input.WifiSsid, "Unicode settings survive the ASCII serial protocol");

var badConnection = new FakeConnection { RejectBegin = true };
try
{
    DeviceProvisioningProtocol.Send(badConnection, settings);
    throw new Exception("Rejected configuration was reported as successful.");
}
catch (InvalidOperationException) { }
Check(!badConnection.Completed, "device rejection stops provisioning");

var oversized = new DeviceConfiguration { WifiSsid = new string('x', 8193) };
try
{
    DeviceProvisioningProtocol.Send(new FakeConnection(), oversized);
    throw new Exception("Oversized configuration was accepted.");
}
catch (InvalidOperationException) { }
Console.WriteLine("Device configuration checks passed.");

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class FakeConnection : IProvisioningConnection
{
    private readonly Queue<string> _responses = new();
    private readonly StringBuilder _data = new();
    private string _digest = "";
    private int _expectedLength;
    public bool RejectBegin { get; set; }
    public bool Completed { get; private set; }
    public string Json => _data.ToString();

    public void WriteLine(string line)
    {
        if (line == "WOLE:HELLO:1") _responses.Enqueue("WOLE:READY:1");
        else if (line.StartsWith("WOLE:BEGIN:"))
        {
            if (RejectBegin) { _responses.Enqueue("WOLE:ERROR:BEGIN"); return; }
            string[] parts = line.Split(':');
            _expectedLength = int.Parse(parts[2]);
            _digest = parts[3];
            _responses.Enqueue("WOLE:BEGIN:OK");
        }
        else if (line.StartsWith("WOLE:DATA:"))
        {
            string chunk = line.Substring("WOLE:DATA:".Length);
            if (chunk.Length == 0 || chunk.Length > 64) throw new Exception("Invalid chunk size.");
            _data.Append(chunk);
            _responses.Enqueue("WOLE:DATA:OK");
        }
        else if (line == "WOLE:END")
        {
            byte[] data = Encoding.UTF8.GetBytes(Json);
            string digest = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
            if (data.Length != _expectedLength || digest != _digest) throw new Exception("Invalid transfer.");
            Completed = true;
            _responses.Enqueue("WOLE:COMPLETE");
        }
        else throw new Exception("Unexpected command.");
    }

    public string ReadLine() => _responses.Dequeue();
}
