# Development USB provisioning

This is a development-only workflow. USB provisioning is not authenticated or
encrypted: anyone with access to the serial port can replace the settings.
Device storage is not encrypted by this project, and the installer also keeps
settings in local files. Do not ship this build or use real credentials on a
device exposed to untrusted people. Secure Boot, flash encryption, encrypted
NVS and signed OTA are not enabled by these changes.

On a test ESP32-S3:

1. Build the Windows provisioner and complete its configuration wizard.
2. Connect the device by USB and select its COM port on the setup page.
3. Use **Flash Development Firmware** once to replace the old firmware with the
   generic image. This is a full firmware upload, not a settings-only flash.
4. Select **Send Settings**. The device validates and saves the settings in NVS
   and restarts. The button also works without reflashing on later changes.
5. Test Wi-Fi, Sinric, wake-on-LAN and PC actions. Keep a working firmware
   image and the existing installer available if you need to revert.

The device accepts a bounded, versioned JSON configuration over USB, checks
the transfer digest and schema, and acknowledges only after saving it. The
digest detects transmission errors; it does not authenticate the sender.
Secrets are not placed in the generated sketch or logged by this protocol.
This does not remove existing plaintext settings from the PC, old builds, or
any previously generated firmware.

To run the offline protocol tests from the repository root:

```text
dotnet run --project WOLe/WOLe.Tests/DeviceConfiguration.Tests.csproj
python -m unittest discover -s WOLe/WOLe.Tests/firmware -v
```

The firmware test requires a C++17 compiler and OpenSSL development headers.
It exercises the actual provisioning code with simulated serial and NVS, not
an ESP32 build or physical hardware.

Mute, unmute and volume action indicators display each colour for 400 ms,
with a 90 ms gap. A newer action indication replaces one already playing.
App-launch responses have a 10-second read timeout; the challenge and other
actions retain their 2-second timeout. A timeout does not prove that the app
failed to start, and the device does not automatically retry the request.
The device processes requests synchronously, so other controls can be delayed
while an app-launch response is pending.
