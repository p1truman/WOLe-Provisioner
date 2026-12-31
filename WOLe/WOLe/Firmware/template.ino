/************************************************************
 *  WOL-e ESP32 Firmware (Power + Enhanced Devices)
 ************************************************************/

#include <WiFi.h>
#include <WiFiUdp.h>
#include <HTTPClient.h>
#include <ArduinoJson.h>
#include <Preferences.h>
#include <SinricPro.h>
#include <SinricProSwitch.h>
#include <Adafruit_NeoPixel.h>
#include <mbedtls/md.h>
#include <mbedtls/sha256.h>

String WIFI_SSID, WIFI_PASSWORD, APP_KEY, APP_SECRET, SHUTDOWN_SECRET;
int PC_COUNT = 0;
String pcPowerDeviceIDs[5];

const int MAX_ENHANCED_DEVICE_COUNT = 20;
int ENHANCED_DEVICE_COUNT = 0;
String enhancedDeviceIDs[MAX_ENHANCED_DEVICE_COUNT];
String pcMacs[5];
String pcShutdownURLs[5];
int enhancedDevicePcIndexes[MAX_ENHANCED_DEVICE_COUNT];
String enhancedActionOn[MAX_ENHANCED_DEVICE_COUNT];
String enhancedActionOff[MAX_ENHANCED_DEVICE_COUNT];

/************************************************************
 *  De-dup state tracking for enhanced switches
 ************************************************************/
bool lastEnhancedState[MAX_ENHANCED_DEVICE_COUNT];
bool lastEnhancedStateKnown[MAX_ENHANCED_DEVICE_COUNT];

/************************************************************
 *  De-dup + sequence state tracking for POWER switches (per PC)
 ************************************************************/
bool lastPowerState[5];
bool lastPowerStateKnown[5];

String powerSeqByPc[5];
unsigned long powerLastEventTimeByPc[5];
const unsigned long powerSeqTimeout = 1000;

/************************************************************
 *  HTTP delivery settings
 ************************************************************/
const uint32_t ACTION_CONNECT_TIMEOUT_MS = 2000;
const uint16_t LAUNCH_APP_RESPONSE_TIMEOUT_MS = 10000;

/************************************************************
 *  RGB LED (WS2812 on GPIO 48)
 ************************************************************/
#define LED_PIN   48
#define LED_COUNT 1

Adafruit_NeoPixel led(LED_COUNT, LED_PIN, NEO_GRB + NEO_KHZ800);

enum LedState {
  LED_OFF,
  LED_BREATH_BLUE,
  LED_SOLID_BLUE,
  LED_FLASH_GREEN,
  LED_FLASH_RED,
  LED_FLASH_YELLOW,
  LED_FLASH_WHITE,
  LED_FLASH_PINK,
  LED_FLASH_ORANGE,
  LED_FLASH_PURPLE,
  LED_FLASH_CYAN,
  LED_FLASH_RAINBOW
};

LedState baseState    = LED_BREATH_BLUE;
LedState currentState = LED_BREATH_BLUE;

unsigned long lastLedUpdate     = 0;
const unsigned long ledInterval = 20;

float breathPhase      = 0.0f;
const float breathStep = 0.05f;

unsigned long flashEndTime   = 0;
unsigned long flashStartTime = 0;
unsigned long flashDuration  = 300;
const unsigned long launchAppRainbowDuration = 2000;

struct ActionBlinkColor {
  uint8_t r, g, b;
};

void startActionBlink(const ActionBlinkColor* colors, unsigned int count);

const ActionBlinkColor muteColors[] = { {255, 0, 0}, {255, 0, 0} };
const ActionBlinkColor unmuteColors[] = { {0, 255, 0}, {0, 255, 0} };
const ActionBlinkColor volumeUpColors[] = { {0, 255, 0}, {255, 220, 0}, {255, 0, 0} };
const ActionBlinkColor volumeDownColors[] = { {255, 0, 0}, {255, 220, 0}, {0, 255, 0} };
const unsigned long actionBlinkOnMs = 400;
const unsigned long actionBlinkOffMs = 90;
const ActionBlinkColor* actionBlinkColors = nullptr;
unsigned int actionBlinkCount = 0;
unsigned int actionBlinkIndex = 0;
unsigned long actionBlinkStarted = 0;
bool actionBlinkOn = false;

bool isFlashState(LedState state) {
  return state == LED_FLASH_GREEN  ||
         state == LED_FLASH_RED    ||
         state == LED_FLASH_YELLOW ||
         state == LED_FLASH_WHITE  ||
         state == LED_FLASH_PINK   ||
         state == LED_FLASH_ORANGE ||
         state == LED_FLASH_PURPLE ||
         state == LED_FLASH_CYAN   ||
         state == LED_FLASH_RAINBOW;
}

void setLED(uint8_t r, uint8_t g, uint8_t b) {
  led.setPixelColor(0, led.Color(r, g, b));
  led.show();
}

void setBaseState(LedState state) {
  baseState = state;
  if (!isFlashState(currentState))
    currentState = baseState;
}

void triggerFlash(LedState flashState) {
  actionBlinkColors = nullptr;
  currentState   = flashState;
  flashStartTime = millis();
  flashDuration  = (flashState == LED_FLASH_RAINBOW) ? launchAppRainbowDuration : 300;
  flashEndTime   = flashStartTime + flashDuration;
}

/************************************************************
 *  Custom blink sequences
 ************************************************************/
void blinkColor(uint8_t r, uint8_t g, uint8_t b, int onMs, int offMs) {
  setLED(r, g, b);
  delay(onMs);
  setLED(0, 0, 0);
  delay(offMs);
}

void startActionBlink(const ActionBlinkColor* colors, unsigned int count) {
  currentState = baseState;
  actionBlinkColors = colors;
  actionBlinkCount = count;
  actionBlinkIndex = 0;
  actionBlinkOn = true;
  actionBlinkStarted = millis();
  setLED(colors[0].r, colors[0].g, colors[0].b);
}

// Distinct connection failure pattern:
// three quick cyan blinks
void playConnectionFailPattern() {
  actionBlinkColors = nullptr;
  blinkColor(0, 255, 255, 80, 70);
  blinkColor(0, 255, 255, 80, 70);
  blinkColor(0, 255, 255, 80, 70);
}

void playActionPattern(const String& action) {
  if (action == "mute")       { startActionBlink(muteColors, 2); return; }
  if (action == "unmute")     { startActionBlink(unmuteColors, 2); return; }
  if (action == "volumeup")   { startActionBlink(volumeUpColors, 3); return; }
  if (action == "volumedown") { startActionBlink(volumeDownColors, 3); return; }

  if (action == "shutdown")   { triggerFlash(LED_FLASH_RED); return; }
  if (action == "restart")    { triggerFlash(LED_FLASH_YELLOW); return; }
  if (action == "sleep")      { triggerFlash(LED_FLASH_PINK); return; }
  if (action == "hibernate")  { triggerFlash(LED_FLASH_WHITE); return; }
  if (action == "lock")       { triggerFlash(LED_FLASH_ORANGE); return; }
  if (action == "screenoff")  { triggerFlash(LED_FLASH_PURPLE); return; }

  if (action == "launchapp1" || action == "launchapp2" ||
      action == "launchapp3" || action == "launchapp4" ||
      action == "launchapp5" || action == "launchapp6" ||
      action == "launchapp7" || action == "launchapp8")
  {
    triggerFlash(LED_FLASH_RAINBOW);
    return;
  }

  triggerFlash(LED_FLASH_WHITE);
}

void updateLed() {
  unsigned long now = millis();

  if (actionBlinkColors != nullptr) {
    unsigned long duration = actionBlinkOn ? actionBlinkOnMs : actionBlinkOffMs;
    if (now - actionBlinkStarted >= duration) {
      actionBlinkStarted = now;
      if (actionBlinkOn) {
        actionBlinkOn = false;
        setLED(0, 0, 0);
      } else if (++actionBlinkIndex < actionBlinkCount) {
        actionBlinkOn = true;
        const ActionBlinkColor& color = actionBlinkColors[actionBlinkIndex];
        setLED(color.r, color.g, color.b);
      } else {
        actionBlinkColors = nullptr;
        lastLedUpdate = now - ledInterval;
      }
    }
    if (actionBlinkColors != nullptr) return;
  }

  if (isFlashState(currentState) && now >= flashEndTime)
    currentState = baseState;

  if (now - lastLedUpdate < ledInterval) return;
  lastLedUpdate = now;

  switch (currentState) {
    case LED_OFF:         setLED(0,0,0);       break;
    case LED_SOLID_BLUE:  setLED(0,0,255);     break;

    case LED_BREATH_BLUE: {
      breathPhase += breathStep;
      if (breathPhase > 2.0f * PI) breathPhase -= 2.0f * PI;
      float normalized = (sin(breathPhase) + 1.0f) * 0.5f;
      setLED(0, 0, (uint8_t)(normalized * 255.0f));
      break;
    }

    case LED_FLASH_GREEN:   setLED(0,255,0);     break;
    case LED_FLASH_RED:     setLED(255,0,0);     break;
    case LED_FLASH_YELLOW:  setLED(255,255,50);  break;
    case LED_FLASH_WHITE:   setLED(255,255,255); break;
    case LED_FLASH_PINK:    setLED(255,0,128);   break;
    case LED_FLASH_ORANGE:  setLED(255,100,0);   break;
    case LED_FLASH_PURPLE:  setLED(200,0,255);   break;
    case LED_FLASH_CYAN:    setLED(0,255,200);   break;

    case LED_FLASH_RAINBOW: {
      float progress = (float)(now - flashStartTime) / (float)launchAppRainbowDuration;
      if (progress < 0.0f) progress = 0.0f;
      if (progress > 1.0f) progress = 1.0f;
      uint16_t hue = (uint16_t)(progress * 65535.0f);
      led.setPixelColor(0, led.gamma32(led.ColorHSV(hue, 255, 255)));
      led.show();
      break;
    }
  }
}

/************************************************************
 *  WOL
 ************************************************************/
WiFiUDP UDP;

void sendWOL(const char* macStr) {
  byte mac[6];
  sscanf(macStr, "%hhx:%hhx:%hhx:%hhx:%hhx:%hhx",
         &mac[0], &mac[1], &mac[2], &mac[3], &mac[4], &mac[5]);

  byte packet[102];
  memset(packet, 0xFF, 6);
  for (int i = 6; i < 102; i += 6)
    memcpy(packet + i, mac, 6);

  UDP.beginPacket("255.255.255.255", 9);
  UDP.write(packet, 102);
  UDP.endPacket();
}

int hexDigit(char c) {
  if (c >= '0' && c <= '9') return c - '0';
  if (c >= 'a' && c <= 'f') return c - 'a' + 10;
  return -1;
}

bool decodeHex(const String& text, uint8_t* output, size_t length) {
  if (text.length() != length * 2) return false;
  for (size_t i = 0; i < length; i++) {
    int high = hexDigit(text[i * 2]);
    int low = hexDigit(text[i * 2 + 1]);
    if (high < 0 || low < 0) return false;
    output[i] = (uint8_t)((high << 4) | low);
  }
  return true;
}

// Development provisioning assumes that anyone with USB access is trusted.
const size_t MAX_CONFIG_BYTES = 8192;
const size_t MAX_SERIAL_LINE = 128;
String serialLine;
String provisioningData;
String expectedDigest;
size_t expectedBytes = 0;
unsigned long lastProvisioningActivity = 0;
bool provisioningActive = false;
bool serialLineOverflow = false;

bool validMac(const char* mac) {
  if (strlen(mac) != 17) return false;
  for (int i = 0; i < 17; i++) {
    char c = mac[i];
    if (i % 3 == 2) {
      if (c != ':') return false;
    } else if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') ||
                 (c >= 'A' && c <= 'F'))) return false;
  }
  return true;
}

bool validSinricUuid(const char* value, size_t offset) {
  for (size_t i = 0; i < 36; i++) {
    char c = value[offset + i];
    if (i == 8 || i == 13 || i == 18 || i == 23) {
      if (c != '-') return false;
    } else if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') ||
                 (c >= 'A' && c <= 'F'))) return false;
  }
  return true;
}

bool readConfig(const char* json, size_t size, bool apply) {
  JsonDocument doc;
  if (deserializeJson(doc, json, size) || doc["Version"] != 1) return false;
  const char* ssid = doc["WifiSsid"];
  const char* password = doc["WifiPassword"];
  const char* appKey = doc["SinricAppKey"];
  const char* appSecret = doc["SinricAppSecret"];
  const char* actionKey = doc["ActionKey"];
  if (!ssid || !ssid[0] || !password || !password[0] || !appKey || !appKey[0] ||
      !appSecret || !appSecret[0] || !actionKey) return false;
  if (strlen(appKey) != 36 || !validSinricUuid(appKey, 0) ||
      strlen(appSecret) != 73 || appSecret[36] != '-' ||
      !validSinricUuid(appSecret, 0) || !validSinricUuid(appSecret, 37)) return false;
  uint8_t key[32];
  if (!decodeHex(String(actionKey), key, sizeof(key))) return false;

  JsonArray pcs = doc["Pcs"].as<JsonArray>();
  if (pcs.isNull() || pcs.size() == 0 || pcs.size() > 5) return false;
  int actionCount = 0;
  for (JsonObject pc : pcs) {
    const char* id = pc["PowerDeviceId"];
    const char* mac = pc["MacAddress"];
    const char* url = pc["ActionUrl"];
    JsonArray actions = pc["Actions"].as<JsonArray>();
    if (!id || !id[0] || !mac || !validMac(mac) || !url ||
        actions.isNull() || actions.size() > 4) return false;
    for (JsonObject action : actions) {
      const char* actionId = action["DeviceId"];
      const char* on = action["On"];
      const char* off = action["Off"];
      if (!actionId || !actionId[0] || !on || !on[0] || !off || !off[0]) return false;
      if (++actionCount > MAX_ENHANCED_DEVICE_COUNT) return false;
    }
  }
  if (!apply) return true;

  WIFI_SSID = ssid;
  WIFI_PASSWORD = password;
  APP_KEY = appKey;
  APP_SECRET = appSecret;
  SHUTDOWN_SECRET = actionKey;
  PC_COUNT = pcs.size();
  ENHANCED_DEVICE_COUNT = 0;
  int pcIndex = 0;
  for (JsonObject pc : pcs) {
    pcPowerDeviceIDs[pcIndex] = pc["PowerDeviceId"].as<const char*>();
    pcMacs[pcIndex] = pc["MacAddress"].as<const char*>();
    pcShutdownURLs[pcIndex] = pc["ActionUrl"].as<const char*>();
    for (JsonObject action : pc["Actions"].as<JsonArray>()) {
      int i = ENHANCED_DEVICE_COUNT++;
      enhancedDeviceIDs[i] = action["DeviceId"].as<const char*>();
      enhancedDevicePcIndexes[i] = pcIndex;
      enhancedActionOn[i] = action["On"].as<const char*>();
      enhancedActionOff[i] = action["Off"].as<const char*>();
    }
    pcIndex++;
  }
  return true;
}

bool loadConfig() {
  Preferences prefs;
  if (!prefs.begin("wole-config", true)) return false;
  size_t size = prefs.getBytesLength("config");
  if (size == 0 || size > MAX_CONFIG_BYTES) {
    prefs.end();
    return false;
  }
  char* data = (char*)malloc(size + 1);
  if (!data) {
    prefs.end();
    return false;
  }
  size_t read = prefs.getBytes("config", data, size);
  prefs.end();
  data[size] = '\0';
  bool valid = read == size && readConfig(data, size, true);
  free(data);
  return valid;
}

void resetProvisioning() {
  provisioningActive = false;
  provisioningData = "";
  expectedDigest = "";
  expectedBytes = 0;
}

void handleProvisioningLine(const String& line) {
  if (line == "WOLE:HELLO:1") {
    resetProvisioning();
    Serial.println("WOLE:READY:1");
    return;
  }
  if (line.startsWith("WOLE:BEGIN:")) {
    resetProvisioning();
    int separator = line.indexOf(':', 11);
    if (separator < 0) {
      Serial.println("WOLE:ERROR:BEGIN");
      return;
    }
    long length = line.substring(11, separator).toInt();
    String digest = line.substring(separator + 1);
    uint8_t digestBytes[32];
    if (length <= 0 || length > MAX_CONFIG_BYTES ||
        !decodeHex(digest, digestBytes, sizeof(digestBytes)) ||
        !provisioningData.reserve(length)) {
      Serial.println("WOLE:ERROR:BEGIN");
      return;
    }
    expectedBytes = length;
    expectedDigest = digest;
    provisioningActive = true;
    lastProvisioningActivity = millis();
    Serial.println("WOLE:BEGIN:OK");
    return;
  }
  if (line.startsWith("WOLE:DATA:") && provisioningActive) {
    String chunk = line.substring(10);
    if (!chunk.length() || chunk.length() > 64 ||
        provisioningData.length() + chunk.length() > expectedBytes ||
        !provisioningData.concat(chunk)) {
      resetProvisioning();
      Serial.println("WOLE:ERROR:DATA");
      return;
    }
    lastProvisioningActivity = millis();
    Serial.println("WOLE:DATA:OK");
    return;
  }
  if (line == "WOLE:END" && provisioningActive) {
    uint8_t digest[32];
    bool valid = provisioningData.length() == expectedBytes &&
      mbedtls_sha256_ret((const unsigned char*)provisioningData.c_str(),
                         provisioningData.length(), digest, 0) == 0;
    String actualDigest;
    const char* hex = "0123456789abcdef";
    if (valid) {
      for (size_t i = 0; i < sizeof(digest); i++) {
        actualDigest += hex[digest[i] >> 4];
        actualDigest += hex[digest[i] & 15];
      }
      valid = actualDigest == expectedDigest &&
              readConfig(provisioningData.c_str(), provisioningData.length(), false);
    }
    if (!valid) {
      resetProvisioning();
      Serial.println("WOLE:ERROR:CONFIG");
      return;
    }
    Preferences prefs;
    if (!prefs.begin("wole-config", false)) {
      resetProvisioning();
      Serial.println("WOLE:ERROR:STORAGE");
      return;
    }
    size_t written = prefs.putBytes("config", provisioningData.c_str(), provisioningData.length());
    prefs.end();
    if (written != provisioningData.length()) {
      resetProvisioning();
      Serial.println("WOLE:ERROR:STORAGE");
      return;
    }
    resetProvisioning();
    Serial.println("WOLE:COMPLETE");
    Serial.flush();
    delay(200);
    ESP.restart();
    return;
  }
}

void handleSerialProvisioning() {
  if (provisioningActive && millis() - lastProvisioningActivity > 30000) {
    resetProvisioning();
    Serial.println("WOLE:ERROR:TIMEOUT");
  }
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\n') {
      if (serialLineOverflow) {
        resetProvisioning();
        Serial.println("WOLE:ERROR:LINE");
      } else {
        handleProvisioningLine(serialLine);
      }
      serialLine = "";
      serialLineOverflow = false;
    } else if (c != '\r') {
      if (serialLine.length() >= MAX_SERIAL_LINE || !serialLine.concat(c))
        serialLineOverflow = true;
    }
  }
}

void sendActionRequest(String baseUrl, String action) {
  uint8_t key[32];
  if (baseUrl.length() == 0 || !decodeHex(String(SHUTDOWN_SECRET), key, sizeof(key))) {
    Serial.println("ERR: Action server address or key is invalid.");
    playConnectionFailPattern();
    return;
  }

  WiFiClient client;
  HTTPClient http;
  http.setConnectTimeout(ACTION_CONNECT_TIMEOUT_MS);
  http.setTimeout(ACTION_CONNECT_TIMEOUT_MS);
  if (!http.begin(client, baseUrl + "/challenge")) {
    Serial.println("ERR: Could not start challenge request.");
    playConnectionFailPattern();
    return;
  }
  int status = http.GET();
  String nonce = status == HTTP_CODE_OK && http.getSize() == 64 ? http.getString() : "";
  http.end();

  uint8_t nonceBytes[32];
  if (!decodeHex(nonce, nonceBytes, sizeof(nonceBytes))) {
    Serial.println("ERR: Action server challenge failed: " + String(status));
    playConnectionFailPattern();
    return;
  }

  String path = "/actions/" + action;
  String message = "WOL-e-action-v1\nPOST\n" + path + "\n" + nonce;
  uint8_t digest[32];
  const mbedtls_md_info_t* md = mbedtls_md_info_from_type(MBEDTLS_MD_SHA256);
  if (md == nullptr || mbedtls_md_hmac(md, key, sizeof(key),
      (const unsigned char*)message.c_str(), message.length(), digest) != 0) {
    Serial.println("ERR: Could not authenticate action.");
    playConnectionFailPattern();
    return;
  }

  const char* hex = "0123456789abcdef";
  char signature[65];
  for (size_t i = 0; i < sizeof(digest); i++) {
    signature[i * 2] = hex[digest[i] >> 4];
    signature[i * 2 + 1] = hex[digest[i] & 15];
  }
  signature[64] = '\0';

  if (!http.begin(client, baseUrl + path)) {
    Serial.println("ERR: Could not start action request.");
    playConnectionFailPattern();
    return;
  }
  http.addHeader("X-WOLe-Nonce", nonce);
  http.addHeader("X-WOLe-Signature", signature);
  if (action.startsWith("launchapp"))
    http.setTimeout(LAUNCH_APP_RESPONSE_TIMEOUT_MS);
  // Arduino-ESP32 2.0.17 omits Content-Length for an empty POST.
  status = http.POST(" ");
  http.end();

  if (status != HTTP_CODE_OK) {
    Serial.println("ERR: Action server rejected or failed action: " + String(status));
    playConnectionFailPattern();
    return;
  }
  playActionPattern(action);
}

/************************************************************
 *  POWER SWITCH SEQUENCE DETECTION (Switch A) - PER PC
 ************************************************************/
void addPowerEvent(int pcIndex, bool state) {
  if (pcIndex < 0 || pcIndex >= PC_COUNT) return;

  unsigned long now = millis();

  if (now - powerLastEventTimeByPc[pcIndex] > powerSeqTimeout)
    powerSeqByPc[pcIndex] = "";

  powerLastEventTimeByPc[pcIndex] = now;
  powerSeqByPc[pcIndex] += (state ? "1" : "0");

  Serial.println("POWER SEQ [PC" + String(pcIndex + 1) + "] = " + powerSeqByPc[pcIndex]);
}

void evaluatePowerSequenceForPc(int pcIndex) {
  if (pcIndex < 0 || pcIndex >= PC_COUNT) return;
  if (powerSeqByPc[pcIndex] == "") return;

  unsigned long now = millis();
  if (now - powerLastEventTimeByPc[pcIndex] < powerSeqTimeout) return;

  String s = powerSeqByPc[pcIndex];
  powerSeqByPc[pcIndex] = "";

  Serial.println("FINAL POWER SEQ [PC" + String(pcIndex + 1) + "] = " + s);

  if (s == "1") {
    sendWOL(pcMacs[pcIndex].c_str());
    triggerFlash(LED_FLASH_GREEN);
    return;
  }

  if (s == "0") {
    sendActionRequest(pcShutdownURLs[pcIndex], "shutdown");
    return;
  }

  if (s == "01") {
    sendActionRequest(pcShutdownURLs[pcIndex], "restart");
    return;
  }
}

/************************************************************
 *  ACTION SWITCH HANDLER (Enhanced Devices)
 *  - Allows both ON/OFF actions
 *  - Suppresses duplicate repeated same-state events
 *  - Volume up/down and one-shot actions are repeatable
 ************************************************************/
bool isRepeatableAction(const String& action) {
  return action == "volumeup"   ||
         action == "volumedown" ||
         action == "lock"       ||
         action == "screenoff"  ||
         action == "sleep"      ||
         action == "hibernate"  ||
         action == "restart"    ||
         action == "shutdown"   ||
         action.startsWith("launchapp");
}

void handleActionSwitch(const String &deviceId, bool state) {
  for (int i = 0; i < ENHANCED_DEVICE_COUNT; i++) {
    if (deviceId == enhancedDeviceIDs[i]) {
      int pcIndex = enhancedDevicePcIndexes[i];
      if (pcIndex < 0 || pcIndex >= PC_COUNT) {
        Serial.println("Invalid PC index for enhanced action.");
        return;
      }

      String action = state ? enhancedActionOn[i] : enhancedActionOff[i];

      if (!isRepeatableAction(action)) {
        if (lastEnhancedStateKnown[i] && lastEnhancedState[i] == state) {
          Serial.println("Ignoring duplicate enhanced state event.");
          return;
        }
      }

      lastEnhancedStateKnown[i] = true;
      lastEnhancedState[i] = state;

      Serial.println("Action switch [PC" + String(pcIndex + 1) + "] state=" + String(state ? "ON" : "OFF") + " -> " + action);
      sendActionRequest(pcShutdownURLs[pcIndex], action);
      return;
    }
  }
}

/************************************************************
 *  SINRIC CALLBACKS
 ************************************************************/
bool onPowerState(const String &deviceId, bool state) {
  for (int i = 0; i < PC_COUNT; i++) {
    if (deviceId == pcPowerDeviceIDs[i]) {
      // Always accept power events (repeatable), even if same state
      lastPowerStateKnown[i] = true;
      lastPowerState[i] = state;

      addPowerEvent(i, state);
      return true;
    }
  }

  handleActionSwitch(deviceId, state);
  return true;
}

/************************************************************
 *  SINRIC SETUP
 ************************************************************/
void setupSinric() {
  for (int i = 0; i < PC_COUNT; i++) {
    if (pcPowerDeviceIDs[i].length() > 5) {
      SinricProSwitch& sw = SinricPro[pcPowerDeviceIDs[i]];
      sw.onPowerState(onPowerState);
    }
  }

  for (int i = 0; i < ENHANCED_DEVICE_COUNT; i++) {
    if (enhancedDeviceIDs[i].length() > 5) {
      SinricProSwitch& sw = SinricPro[enhancedDeviceIDs[i]];
      sw.onPowerState(onPowerState);
    }
  }

  SinricPro.onConnected([]() {
    Serial.println("Connected to SinricPro");
    setBaseState(LED_SOLID_BLUE);
  });

  SinricPro.onDisconnected([]() {
    Serial.println("Disconnected from SinricPro");
    setBaseState(LED_BREATH_BLUE);
  });

  SinricPro.begin(APP_KEY, APP_SECRET);
}

/************************************************************
 *  SETUP
 ************************************************************/
void setup() {
  Serial.begin(115200);
  delay(300);

  for (int i = 0; i < MAX_ENHANCED_DEVICE_COUNT; i++) {
    lastEnhancedStateKnown[i] = false;
    lastEnhancedState[i] = false;
  }

  for (int i = 0; i < 5; i++) {
    lastPowerStateKnown[i] = false;
    lastPowerState[i] = false;
    powerSeqByPc[i] = "";
    powerLastEventTimeByPc[i] = 0;
  }

  led.begin();
  led.setBrightness(255);
  setBaseState(LED_BREATH_BLUE);
  updateLed();

  if (!loadConfig()) {
    Serial.println("WOL-e is not configured. Waiting for USB provisioning.");
    while (true) {
      handleSerialProvisioning();
      updateLed();
      delay(10);
    }
  }

  Serial.println("Connecting to WiFi...");
  WiFi.begin(WIFI_SSID.c_str(), WIFI_PASSWORD.c_str());

  while (WiFi.status() != WL_CONNECTED) {
    handleSerialProvisioning();
    updateLed();
    delay(10);
  }

  Serial.println("WiFi connected");
  Serial.print("ESP32 IP Address: ");
  Serial.println(WiFi.localIP());

  UDP.begin(9);
  setupSinric();
}

/************************************************************
 *  LOOP
 ************************************************************/
void loop() {
  handleSerialProvisioning();
  if (WiFi.status() != WL_CONNECTED)
    setBaseState(LED_BREATH_BLUE);
  else if (!isFlashState(currentState))
    setBaseState(LED_SOLID_BLUE);

  updateLed();
  SinricPro.handle();

  for (int i = 0; i < PC_COUNT; i++) {
    evaluatePowerSequenceForPc(i);
  }
}