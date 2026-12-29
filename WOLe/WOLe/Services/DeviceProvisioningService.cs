using System.IO.Ports;
using System.Text;
using System.Threading.Tasks;

namespace WOLe.Provisioner.Services
{
    public static class DeviceProvisioningService
    {
        public static Task ProvisionAsync(string portName, DeviceConfiguration settings) => Task.Run(() =>
        {
            using var port = new SerialPort(portName, 115200)
            {
                NewLine = "\n",
                Encoding = Encoding.ASCII,
                ReadTimeout = 500,
                WriteTimeout = 5000
            };
            port.Open();
            DeviceProvisioningProtocol.Send(new SerialConnection(port), settings);
        });

        private sealed class SerialConnection : IProvisioningConnection
        {
            private readonly SerialPort _port;
            public SerialConnection(SerialPort port) => _port = port;
            public void WriteLine(string value) => _port.WriteLine(value);
            public string ReadLine() => _port.ReadLine();
        }
    }
}
