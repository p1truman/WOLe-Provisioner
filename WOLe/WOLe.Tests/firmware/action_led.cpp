#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <iostream>
#include <string>

#define PI 3.14159265358979323846

class String {
 public:
  String(const char* value) : value_(value) {}
  bool operator==(const char* value) const { return value_ == value; }
 private:
  std::string value_;
};

struct FakeLed {
  uint32_t color = 0;
  uint32_t Color(uint8_t r, uint8_t g, uint8_t b) {
    return (uint32_t(r) << 16) | (uint32_t(g) << 8) | b;
  }
  void setPixelColor(int, uint32_t value) { color = value; }
  void show() {}
  uint32_t ColorHSV(uint16_t, uint8_t, uint8_t) { return 0; }
  uint32_t gamma32(uint32_t value) { return value; }
} led;

unsigned long nowMs = 0;
unsigned long millis() { return nowMs; }
void delay(unsigned long ms) { nowMs += ms; }

#include "firmware_led.inc"

void check(bool condition, const char* message) {
  if (!condition) {
    std::cerr << message << '\n';
    std::exit(1);
  }
}

void testPattern(const char* action, const uint32_t* colors, int count) {
  setBaseState(LED_SOLID_BLUE);
  playActionPattern(action);
  for (int i = 0; i < count; ++i) {
    check(led.color == colors[i], "incorrect flash color");
    nowMs += 399;
    updateLed();
    check(led.color == colors[i], "flash ended too early");
    nowMs++;
    updateLed();
    check(led.color == 0, "flash did not end after 400 ms");
    nowMs += 89;
    updateLed();
    check(led.color == 0, "gap ended too early");
    nowMs++;
    updateLed();
  }
  check(led.color == 0x0000ff, "base LED state not restored");
}

int main() {
  const uint32_t mute[] = {0xff0000, 0xff0000};
  const uint32_t unmute[] = {0x00ff00, 0x00ff00};
  const uint32_t up[] = {0x00ff00, 0xffdc00, 0xff0000};
  const uint32_t down[] = {0xff0000, 0xffdc00, 0x00ff00};
  testPattern("mute", mute, 2);
  testPattern("unmute", unmute, 2);
  testPattern("volumeup", up, 3);
  testPattern("volumedown", down, 3);

  playActionPattern("mute");
  setBaseState(LED_BREATH_BLUE);
  nowMs += 100;
  updateLed();
  check(led.color == 0xff0000, "base state interrupted an action");
  playActionPattern("unmute");
  check(led.color == 0x00ff00, "new action did not replace previous animation");
  triggerFlash(LED_FLASH_RED);
  nowMs += 20;
  updateLed();
  check(led.color == 0xff0000, "single flash did not interrupt action animation");
  playActionPattern("volumeup");
  playConnectionFailPattern();
  check(actionBlinkColors == nullptr, "connection failure did not cancel action animation");
}
