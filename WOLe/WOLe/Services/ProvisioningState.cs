using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using WOLe.Security;
using WOLe.Provisioner.Models;

namespace WOLe.Provisioner.Services
{
    public static class ProvisioningState
    {
        private static bool _isLoaded;

        private static readonly string ConfigPath =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WOL-e",
                "provisioning.json");

        public static ProvisioningConfig Current { get; private set; } = new();

        public static void Ensure()
        {
            if (_isLoaded)
                return;

            if (File.Exists(ConfigPath))
            {
                Current = DeserializeSettings(File.ReadAllText(ConfigPath));
            }

            Normalize(Current);
            Save();
            _isLoaded = true;
        }

        public static void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);

            AtomicSettingsFile.Write(ConfigPath, SerializeSettings(Current));
        }

        internal static ProvisioningConfig DeserializeSettings(string json)
        {
            var loaded = JsonSerializer.Deserialize<ProvisioningConfig>(json)
                ?? throw new InvalidDataException("WOL-e settings file is empty or invalid; it has not been overwritten.");
            loaded.WifiPassword = ProtectedSecrets.Read(loaded.WifiPassword ?? "");
            loaded.SinricAppKey = ProtectedSecrets.Read(loaded.SinricAppKey ?? "");
            loaded.SinricAppSecret = ProtectedSecrets.Read(loaded.SinricAppSecret ?? "");
            loaded.ShutdownSecret = ProtectedSecrets.Read(loaded.ShutdownSecret ?? "");
            return loaded;
        }

        internal static string SerializeSettings(ProvisioningConfig config)
        {
            var settings = JsonSerializer.SerializeToNode(config)!.AsObject();
            settings[nameof(config.WifiPassword)] = ProtectedSecrets.Protect(config.WifiPassword ?? "");
            settings[nameof(config.SinricAppKey)] = ProtectedSecrets.Protect(config.SinricAppKey ?? "");
            settings[nameof(config.SinricAppSecret)] = ProtectedSecrets.Protect(config.SinricAppSecret ?? "");
            settings[nameof(config.ShutdownSecret)] = ProtectedSecrets.Protect(config.ShutdownSecret ?? "");
            return settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        public static void Update(ProvisioningConfig cfg)
        {
            Current = cfg ?? new ProvisioningConfig();
            Normalize(Current);
            Save();
        }

        private static void Normalize(ProvisioningConfig cfg)
        {
            cfg.Pcs ??= new();

            // Ensure at least one PC exists, but DO NOT prefill IP, port, or enhanced devices
            if (cfg.Pcs.Count == 0)
            {
                cfg.Pcs.Add(new PcConfig
                {
                    Name = "Local PC",
                    IpAddress = "",
                    Port = 5050,
                    EnhancedDevices = new()
                });
            }

            // Ensure EnhancedDevices list exists
            foreach (var pc in cfg.Pcs)
            {
                pc.EnhancedDevices ??= new();

                // Remove legacy auto-migration that created unwanted devices
                if (!string.IsNullOrWhiteSpace(pc.ActionDeviceId) &&
                    !pc.EnhancedDevices.Any(d => d.DeviceId == pc.ActionDeviceId))
                {
                    // Do NOT auto-create enhanced devices anymore
                }
            }
        }
    }
}
