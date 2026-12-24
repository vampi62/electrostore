#ifndef CONFIG_H
#define CONFIG_H

// WiFi AP configuration
#define AP_SSID "ESP_Config"
#define AP_PASSWORD "ConfigPass"

// WiFi Client configuration
#define WIFI_CONNECT_TIMEOUT 10000  // 10 seconds
#define WIFI_MAX_RETRIES 3

// Storage configuration
#define CONFIG_FILE      "/config.json"
#define AUTH_FILE        "/auth.json"
#define MQTT_CONFIG_FILE "/mqtt_config.json"
#define MQTT_CA_FILE     "/mqtt_ca.pem"      // optional custom CA certificate (PEM) for MQTT over TLS

// Firmware update: the modular code lives in src/update/ (README.md there, every option and its default in
// UpdateConfig.h). A method is only compiled when its files are present: to drop one, delete its files or set
// -DUPDATE_ENABLE_ARDUINO_OTA=0 / UPDATE_ENABLE_HTTP_PULL=0 / UPDATE_ENABLE_WEB_UPLOAD=0 (e.g. in platformio.ini).
// Settings of this project:
#define UPDATE_OTA_HOSTNAME  "ESP32_StoreLed"   // ArduinoOTA (PlatformIO upload_protocol = espota)
#define UPDATE_OTA_PASSWORD  "electostore"      // replaced by the web interface password once one is set
#define UPDATE_OTA_PORT      8100
#define UPDATE_OTA_WINDOW_MS 300000             // the OTA window opened from the web interface stays open 5 minutes
#define UPDATE_MQTT_SUBTOPIC "update"           // electrostore/<topic>/update: command of the http-pull method

// MQTT configuration
#define MQTT_RECONNECT_INTERVAL 5000          // ms between reconnection attempts
#define MQTT_BASE_TOPIC         "electrostore"
#define MQTT_CLIENT_PREFIX      "ESP32"
#define MQTT_BUFFER_SIZE          4096  // MQTT buffer size (must be >= the maximum expected message size)
#define MQTT_DEFAULT_PORT         1883  // plain MQTT
#define MQTT_DEFAULT_TLS_PORT     8883  // MQTT over TLS
#define MQTT_CA_MAX_LENGTH        4096  // maximum size of a custom CA certificate (PEM)
// TLS certificate validation needs a valid date. NTP server priority: the one set in the MQTT settings page,
// else the one offered by DHCP (option 42), else these public defaults (also used as fallbacks for DHCP).
#define MQTT_NTP_SERVER_1         "pool.ntp.org"
#define MQTT_NTP_SERVER_2         "time.google.com"
#define MQTT_NTP_MAX_LENGTH       100
#define MQTT_MIN_VALID_EPOCH      1700000000UL    // any time before this means NTP is not synchronised yet
#if defined(ESP8266)
// BearSSL buffers (RAM is limited on ESP8266). RX must hold the largest TLS record sent by the broker, usually its
// certificate chain: about 4.4 KB with the current Let's Encrypt chain.
#define MQTT_TLS_RX_BUFFER        5120
#define MQTT_TLS_TX_BUFFER        1024
// Firmware download over https: a whole file comes in 16 KB TLS records, too big for the free heap. It is asked in
// small ranges instead, so that the same buffer as MQTT is enough.
#define UPDATE_PULL_TLS_RX_BUFFER MQTT_TLS_RX_BUFFER
#define UPDATE_PULL_CHUNK_SIZE    3072
#endif

// StripLed configuration
#define LED_COUNT 30
#define HAS_LED_IN_BOX true
#if defined(ESP32)
#define LED_PIN 15
#elif defined(ESP8266)
#define LED_PIN 2
#else
#error "board not supported"
#endif

// Web server configuration
#define WEB_SERVER_PORT 80

// Firmware version. The CI workflow injects it at build time (-DFIRMWARE_VERSION="1.3.0", derived from the git tag);
// a local build without that flag reports "dev".
#ifndef FIRMWARE_VERSION
#define FIRMWARE_VERSION "dev"
#endif
#define VERSION FIRMWARE_VERSION

// Platform identifier, reported to the server so it only offers a compatible firmware binary.
#if defined(ESP32)
#define FIRMWARE_PLATFORM "esp32"
#elif defined(ESP8266)
#define FIRMWARE_PLATFORM "esp8266"
#endif

#endif