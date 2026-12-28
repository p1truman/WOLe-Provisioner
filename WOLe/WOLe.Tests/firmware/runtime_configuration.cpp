#include <ArduinoJson.h>
#include <openssl/sha.h>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <deque>
#include <iostream>
#include <string>
#include <vector>

class String {
 public:
  String() = default;
  String(const char* value) : value_(value) {}
  String(std::string value) : value_(value) {}
  size_t length() const { return value_.length(); }
  const char* c_str() const { return value_.c_str(); }
  char operator[](size_t i) const { return value_[i]; }
  bool operator==(const String& other) const { return value_ == other.value_; }
  bool operator==(const char* other) const { return value_ == other; }
  bool startsWith(const char* prefix) const { return value_.rfind(prefix, 0) == 0; }
  int indexOf(char c, size_t from) const {
    size_t i = value_.find(c, from);
    return i == std::string::npos ? -1 : static_cast<int>(i);
  }
  String substring(size_t start) const { return value_.substr(start); }
  String substring(size_t start, size_t end) const { return value_.substr(start, end - start); }
  long toInt() const { return std::strtol(value_.c_str(), nullptr, 10); }
  bool reserve(size_t size) { value_.reserve(size); return true; }
  bool concat(const String& other) { value_ += other.value_; return true; }
  bool concat(char c) { value_ += c; return true; }
  String& operator+=(char c) { value_ += c; return *this; }
 private:
  std::string value_;
};

struct FakeSerial {
  std::deque<char> input;
  std::vector<std::string> output;
  size_t available() const { return input.size(); }
  int read() { char c = input.front(); input.pop_front(); return c; }
  void println(const char* line) { output.emplace_back(line); }
  void flush() {}
} Serial;

struct FakeEsp {
  bool restarted = false;
  void restart() { restarted = true; }
} ESP;

static std::vector<char> stored;
static bool failStorage = false;
class Preferences {
 public:
  bool begin(const char*, bool) { return !failStorage; }
  void end() {}
  size_t getBytesLength(const char*) { return stored.size(); }
  size_t getBytes(const char*, void* buffer, size_t size) {
    std::memcpy(buffer, stored.data(), size);
    return size;
  }
  size_t putBytes(const char*, const void* data, size_t size) {
    const char* bytes = static_cast<const char*>(data);
    stored.assign(bytes, bytes + size);
    return size;
  }
};

static unsigned long clockMs = 0;
unsigned long millis() { return clockMs; }
void delay(unsigned long ms) { clockMs += ms; }
int mbedtls_sha256_ret(const unsigned char* data, size_t size, unsigned char* output, int) {
  SHA256(data, size, output);
  return 0;
}

String WIFI_SSID, WIFI_PASSWORD, APP_KEY, APP_SECRET, SHUTDOWN_SECRET;
int PC_COUNT = 0;
constexpr int MAX_ENHANCED_DEVICE_COUNT = 20;
int ENHANCED_DEVICE_COUNT = 0;
String pcPowerDeviceIDs[5], enhancedDeviceIDs[20], pcMacs[5], pcShutdownURLs[5];
String enhancedActionOn[20], enhancedActionOff[20];
int enhancedDevicePcIndexes[20];

#include "firmware_provisioning.inc"

static void check(bool result, const char* message) {
  if (!result) { std::cerr << message << '\n'; std::exit(1); }
}

static std::string send(const std::string& line) {
  size_t count = Serial.output.size();
  for (char c : line + "\n") Serial.input.push_back(c);
  handleSerialProvisioning();
  check(Serial.output.size() == count + 1, "expected exactly one response");
  return Serial.output.back();
}

static std::string digestOf(const std::string& value) {
  unsigned char digest[32];
  SHA256(reinterpret_cast<const unsigned char*>(value.data()), value.size(), digest);
  const char* hex = "0123456789abcdef";
  std::string out;
  for (unsigned char c : digest) { out += hex[c >> 4]; out += hex[c & 15]; }
  return out;
}

static void transfer(const std::string& json, const std::string& digest, const char* expected) {
  check(send("WOLE:HELLO:1") == "WOLE:READY:1", "handshake");
  check(send("WOLE:BEGIN:" + std::to_string(json.size()) + ":" + digest) == "WOLE:BEGIN:OK", "begin");
  for (size_t i = 0; i < json.size(); i += 64)
    check(send("WOLE:DATA:" + json.substr(i, 64)) == "WOLE:DATA:OK", "chunk");
  check(send("WOLE:END") == expected, "finish");
}

int main() {
  const std::string uuid = "12345678-1234-1234-1234-123456789abc";
  const std::string json =
    "{\"Version\":1,\"WifiSsid\":\"Test \\u00e9\",\"WifiPassword\":\"pass\","
    "\"SinricAppKey\":\"" + uuid + "\",\"SinricAppSecret\":\"" + uuid + "-" + uuid +
    "\",\"ActionKey\":\"" + std::string(64, 'a') +
    "\",\"Pcs\":[{\"PowerDeviceId\":\"power\",\"MacAddress\":\"01:23:45:67:89:ab\","
    "\"ActionUrl\":\"http://192.0.2.1:5050\",\"Actions\":["
    "{\"DeviceId\":\"enhanced\",\"On\":\"mute\",\"Off\":\"volumeup\"}]}]}";

  check(!loadConfig(), "empty storage must not load");
  transfer(json, digestOf(json), "WOLE:COMPLETE");
  check(ESP.restarted && loadConfig(), "valid configuration persists and loads");
  check(PC_COUNT == 1 && ENHANCED_DEVICE_COUNT == 1 &&
        pcPowerDeviceIDs[0] == "power" && enhancedDeviceIDs[0] == "enhanced" &&
        enhancedActionOn[0] == "mute" && WIFI_SSID == "Test \xc3\xa9", "loaded values");

  const auto previous = stored;
  transfer(json, std::string(64, '0'), "WOLE:ERROR:CONFIG");
  check(stored == previous, "bad digest must not replace configuration");
  std::string invalid = json;
  invalid.replace(invalid.find("01:23:45:67:89:ab"), 17, "bad-mac-address!!");
  transfer(invalid, digestOf(invalid), "WOLE:ERROR:CONFIG");
  check(stored == previous, "invalid configuration must not be stored");
  invalid = json;
  invalid.replace(invalid.find(uuid), uuid.size(), std::string(36, 'z'));
  transfer(invalid, digestOf(invalid), "WOLE:ERROR:CONFIG");
  check(stored == previous, "invalid Sinric credentials must not be stored");
  failStorage = true;
  transfer(json, digestOf(json), "WOLE:ERROR:STORAGE");
  failStorage = false;
  check(stored == previous, "storage failure must not report success");
  check(send(std::string(129, 'x')) == "WOLE:ERROR:LINE", "oversized serial line rejected");
  check(send("WOLE:BEGIN:8193:" + std::string(64, '0')) == "WOLE:ERROR:BEGIN", "oversized configuration rejected");
  check(send("WOLE:BEGIN:" + std::to_string(json.size()) + ":" + digestOf(json)) == "WOLE:BEGIN:OK", "partial transfer begin");
  check(send("WOLE:DATA:" + json.substr(0, 64)) == "WOLE:DATA:OK", "partial transfer chunk");
  clockMs += 30001;
  size_t count = Serial.output.size();
  handleSerialProvisioning();
  check(Serial.output.size() == count + 1 && Serial.output.back() == "WOLE:ERROR:TIMEOUT" &&
        stored == previous, "interrupted transfer times out without changing storage");
}
