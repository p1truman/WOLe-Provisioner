#include <cstdint>
#include <cstdlib>
#include <iostream>
#include <string>
#include <vector>

class String {
 public:
  String(const char* value) : value_(value) {}
  String(std::string value) : value_(value) {}
  String(int value) : value_(std::to_string(value)) {}
  size_t length() const { return value_.length(); }
  const char* c_str() const { return value_.c_str(); }
  bool startsWith(const char* prefix) const { return value_.rfind(prefix, 0) == 0; }
  friend String operator+(const String& a, const String& b) {
    return a.value_ + b.value_;
  }
 private:
  std::string value_;
};

struct FakeSerial {
  void println(const String&) {}
} Serial;

String SHUTDOWN_SECRET(std::string(64, 'a'));
bool decodeHex(const String& text, uint8_t*, size_t size) {
  return text.length() == size * 2;
}
struct mbedtls_md_info_t {};
const int MBEDTLS_MD_SHA256 = 1;
const mbedtls_md_info_t* mbedtls_md_info_from_type(int) {
  static mbedtls_md_info_t info;
  return &info;
}
int mbedtls_md_hmac(const mbedtls_md_info_t*, const uint8_t*, size_t,
                    const unsigned char*, size_t, uint8_t* digest) {
  for (int i = 0; i < 32; ++i) digest[i] = 0;
  return 0;
}

class WiFiClient {};
const int HTTP_CODE_OK = 200;
int challengeStatus = HTTP_CODE_OK;
int actionStatus = HTTP_CODE_OK;
int requestCount = 0;
int failureCount = 0;
int successCount = 0;
uint16_t connectTimeout = 0;
std::vector<uint16_t> requestTimeouts;
std::vector<std::string> requests;

class HTTPClient {
 public:
  void setConnectTimeout(uint16_t value) { connectTimeout = value; }
  void setTimeout(uint16_t value) { timeout_ = value; }
  bool begin(WiFiClient&, const String& url) { url_ = url.c_str(); return true; }
  int GET() {
    requestTimeouts.push_back(timeout_);
    requests.push_back(url_);
    return challengeStatus;
  }
  int getSize() { return 64; }
  String getString() { return std::string(64, 'a'); }
  void end() {}
  void addHeader(const char*, const String&) {}
  int POST(const char*) {
    ++requestCount;
    requestTimeouts.push_back(timeout_);
    requests.push_back(url_);
    return actionStatus;
  }
 private:
  uint16_t timeout_ = 0;
  std::string url_;
};

void playConnectionFailPattern() { ++failureCount; }
void playActionPattern(const String&) { ++successCount; }

#include "firmware_action_request.inc"

void check(bool condition, const char* message) {
  if (!condition) {
    std::cerr << message << '\n';
    std::exit(1);
  }
}

void reset() {
  challengeStatus = actionStatus = HTTP_CODE_OK;
  requestCount = failureCount = successCount = 0;
  connectTimeout = 0;
  requestTimeouts.clear();
  requests.clear();
}

void testSuccess(const char* action, uint16_t expectedTimeout) {
  reset();
  sendActionRequest("http://server", action);
  check(connectTimeout == 2000, "connection timeout changed");
  check(requestTimeouts == std::vector<uint16_t>({2000, expectedTimeout}),
        "incorrect challenge or action read timeout");
  check(requests == std::vector<std::string>({"http://server/challenge",
                                               std::string("http://server/actions/") + action}),
        "incorrect request sequence");
  check(requestCount == 1 && successCount == 1 && failureCount == 0,
        "successful action indication");
}

int main() {
  testSuccess("launchapp1", 10000);
  testSuccess("launchapp8", 10000);
  testSuccess("volumeup", 2000);

  reset();
  actionStatus = -11;
  sendActionRequest("http://server", "launchapp1");
  check(requestCount == 1 && failureCount == 1 && successCount == 0,
        "timed-out launch must not retry or report success");

  reset();
  challengeStatus = -11;
  sendActionRequest("http://server", "launchapp1");
  check(requestTimeouts == std::vector<uint16_t>({2000}) && requestCount == 0 &&
        failureCount == 1 && successCount == 0,
        "challenge failure must not send an action");
}
