using System;
using System.IO;

namespace WOLe.Provisioner.Services
{
    public class FirmwareBuilder
    {
        public string BuildFirmware()
        {
            string source = Path.Combine(AppContext.BaseDirectory, "Firmware", "template.ino");
            if (!File.Exists(source))
                throw new FileNotFoundException("Firmware template not found", source);

            string directory = Path.Combine(Path.GetTempPath(), "WOL-e",
                Guid.NewGuid().ToString("N"), "WOL-e_Firmware");
            Directory.CreateDirectory(directory);
            string destination = Path.Combine(directory, "WOL-e_Firmware.ino");
            File.Copy(source, destination, true);
            return destination;
        }
    }
}
