using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WOLe.Provisioner.Services
{
    public interface IProvisioningConnection
    {
        void WriteLine(string value);
        string ReadLine();
    }

    public static class DeviceProvisioningProtocol
    {
        private const int MaxConfigBytes = 8192;
        private const int ChunkSize = 64;

        public static void Send(IProvisioningConnection connection, DeviceConfiguration settings)
        {
            string json = JsonSerializer.Serialize(settings);
            byte[] data = Encoding.UTF8.GetBytes(json);
            if (data.Length == 0 || data.Length > MaxConfigBytes || data.Length != json.Length)
                throw new InvalidOperationException("Device configuration exceeds the supported size or encoding.");

            string digest = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
            WaitUntilReady(connection);
            connection.WriteLine($"WOLE:BEGIN:{data.Length}:{digest}");
            WaitFor(connection, "WOLE:BEGIN:OK", TimeSpan.FromSeconds(10));

            for (int offset = 0; offset < json.Length; offset += ChunkSize)
            {
                connection.WriteLine("WOLE:DATA:" + json.Substring(offset, Math.Min(ChunkSize, json.Length - offset)));
                WaitFor(connection, "WOLE:DATA:OK", TimeSpan.FromSeconds(10));
            }

            connection.WriteLine("WOLE:END");
            WaitFor(connection, "WOLE:COMPLETE", TimeSpan.FromSeconds(15));
        }

        private static void WaitUntilReady(IProvisioningConnection connection)
        {
            var timer = Stopwatch.StartNew();
            long lastHello = -1000;
            while (timer.Elapsed < TimeSpan.FromSeconds(30))
            {
                if (timer.ElapsedMilliseconds - lastHello >= 1000)
                {
                    connection.WriteLine("WOLE:HELLO:1");
                    lastHello = timer.ElapsedMilliseconds;
                }
                try
                {
                    if (connection.ReadLine().TrimEnd('\r', '\n') == "WOLE:READY:1") return;
                }
                catch (TimeoutException) { }
            }
            throw new TimeoutException("The device did not respond to USB provisioning.");
        }

        private static void WaitFor(IProvisioningConnection connection, string expected, TimeSpan timeout)
        {
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < timeout)
            {
                string response;
                try { response = connection.ReadLine().TrimEnd('\r', '\n'); }
                catch (TimeoutException) { continue; }
                if (response == expected) return;
                if (response == "WOLE:ERROR:CONFIG")
                    throw new InvalidOperationException("The device rejected the settings. Check the Sinric credentials, PC MAC addresses, and action key.");
                if (response == "WOLE:ERROR:STORAGE")
                    throw new InvalidOperationException("The device could not save the settings to its storage.");
                if (response.StartsWith("WOLE:ERROR:", StringComparison.Ordinal))
                    throw new InvalidOperationException("The device rejected the USB provisioning request.");
            }
            throw new TimeoutException("The device did not respond to USB provisioning.");
        }
    }
}
