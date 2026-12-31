import pathlib
import subprocess
import tempfile
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
SKETCH = ROOT / "WOLe" / "Firmware" / "template.ino"
ARDUINO_JSON = ROOT / "WOLe" / "Tools" / "ArduinoJson" / "src"
HARNESS = pathlib.Path(__file__).with_name("runtime_configuration.cpp")


class FirmwareConfigurationTests(unittest.TestCase):
    def test_action_request_timeouts(self):
        source = SKETCH.read_text(encoding="utf-8")
        constants_start = source.index("const uint32_t ACTION_CONNECT_TIMEOUT_MS")
        constants_end = source.index("/************************************************************", constants_start)
        start = source.index("void sendActionRequest(")
        end = source.index("/************************************************************", start)
        harness = pathlib.Path(__file__).with_name("action_request.cpp")
        with tempfile.TemporaryDirectory() as directory:
            path = pathlib.Path(directory)
            (path / "firmware_action_request.inc").write_text(
                source[constants_start:constants_end] + source[start:end], encoding="utf-8"
            )
            executable = path / "request-test"
            subprocess.run(
                ["g++", "-std=c++17", "-Werror", "-I", str(path),
                 str(harness), "-o", str(executable)],
                check=True,
            )
            subprocess.run([str(executable)], check=True)

    def test_action_led_patterns(self):
        source = SKETCH.read_text(encoding="utf-8")
        start = source.index("enum LedState {")
        end = source.index("/************************************************************\n *  WOL\n", start)
        harness = pathlib.Path(__file__).with_name("action_led.cpp")
        with tempfile.TemporaryDirectory() as directory:
            path = pathlib.Path(directory)
            (path / "firmware_led.inc").write_text(source[start:end], encoding="utf-8")
            executable = path / "led-test"
            subprocess.run(
                ["g++", "-std=c++17", "-Werror", "-I", str(path),
                 str(harness), "-o", str(executable)],
                check=True,
            )
            subprocess.run([str(executable)], check=True)

    def test_device_protocol_and_storage(self):
        source = SKETCH.read_text(encoding="utf-8")
        start = source.index("int hexDigit(char c)")
        end = source.index("void sendActionRequest(", start)
        with tempfile.TemporaryDirectory() as directory:
            path = pathlib.Path(directory)
            (path / "firmware_provisioning.inc").write_text(source[start:end], encoding="utf-8")
            executable = path / "firmware-test"
            subprocess.run(
                ["g++", "-std=c++17", "-Werror", "-Wno-deprecated-declarations",
                 "-I", str(path), "-I", str(ARDUINO_JSON), str(HARNESS),
                 "-lcrypto", "-o", str(executable)],
                check=True,
            )
            subprocess.run([str(executable)], check=True)


if __name__ == "__main__":
    unittest.main()
