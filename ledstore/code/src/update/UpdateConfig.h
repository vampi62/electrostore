#ifndef UPDATE_CONFIG_H
#define UPDATE_CONFIG_H

// Options of the firmware update module (see README.md in this folder).
//
// Every option has a default here and can be overridden BEFORE this file is read, either in the project's config.h
// or per environment with build_flags (-DUPDATE_ENABLE_WEB_UPLOAD=0 ...).

#if __has_include("config.h")
  #include "config.h"
#endif

// ─── Methods ─────────────────────────────────────────────────────────────────────────────────────────────────────────
// A method is enabled when its files are present, so deleting UpdateXxx.h/.cpp is enough to drop it. Set the flag to 0
// to keep the files but compile the method out. A disabled method is not compiled at all (empty translation unit).
//
//   ARDUINO_OTA  firmware pushed from PlatformIO / Arduino IDE (espota), only while an "OTA window" is open
//   HTTP_PULL    firmware downloaded from a URL (HTTP/HTTPS) given by a command, e.g. received over MQTT
//   WEB_UPLOAD   .bin file uploaded from a browser to the project's ESPAsyncWebServer
#ifndef UPDATE_ENABLE_ARDUINO_OTA
  #if __has_include("UpdateArduinoOTA.h")
    #define UPDATE_ENABLE_ARDUINO_OTA 1
  #else
    #define UPDATE_ENABLE_ARDUINO_OTA 0
  #endif
#endif
#ifndef UPDATE_ENABLE_HTTP_PULL
  #if __has_include("UpdateHttpPull.h")
    #define UPDATE_ENABLE_HTTP_PULL 1
  #else
    #define UPDATE_ENABLE_HTTP_PULL 0
  #endif
#endif
#ifndef UPDATE_ENABLE_WEB_UPLOAD
  #if __has_include("UpdateWebUpload.h")
    #define UPDATE_ENABLE_WEB_UPLOAD 1
  #else
    #define UPDATE_ENABLE_WEB_UPLOAD 0
  #endif
#endif

// ─── Core ────────────────────────────────────────────────────────────────────────────────────────────────────────────
#ifndef UPDATE_MAX_METHODS
#define UPDATE_MAX_METHODS        4
#endif
#ifndef UPDATE_ERROR_MAX_LENGTH
#define UPDATE_ERROR_MAX_LENGTH   96     // last error message kept by the manager
#endif

// ─── ARDUINO_OTA ─────────────────────────────────────────────────────────────────────────────────────────────────────
#ifndef UPDATE_OTA_HOSTNAME
#define UPDATE_OTA_HOSTNAME       "ESP_Update"
#endif
#ifndef UPDATE_OTA_PORT
#define UPDATE_OTA_PORT           3232
#endif
#ifndef UPDATE_OTA_PASSWORD
#define UPDATE_OTA_PASSWORD       ""     // empty: no password until setPassword() is called
#endif
#ifndef UPDATE_OTA_WINDOW_MS
#define UPDATE_OTA_WINDOW_MS      300000 // how long an OTA window stays open
#endif

// ─── HTTP_PULL ───────────────────────────────────────────────────────────────────────────────────────────────────────
#ifndef UPDATE_PULL_TIMEOUT_MS
#define UPDATE_PULL_TIMEOUT_MS    30000  // no data received for this long = download aborted
#endif
#ifndef UPDATE_PULL_MAX_URL_LENGTH
#define UPDATE_PULL_MAX_URL_LENGTH 512
#endif
#ifndef UPDATE_PULL_CLOCK_TIMEOUT_MS
#define UPDATE_PULL_CLOCK_TIMEOUT_MS 15000 // max wait for a valid clock before an https download
#endif
#ifndef UPDATE_MIN_VALID_EPOCH
#define UPDATE_MIN_VALID_EPOCH    1700000000UL // any time before this means the clock is not set yet
#endif
#ifndef UPDATE_PULL_TLS_RX_BUFFER
#define UPDATE_PULL_TLS_RX_BUFFER 4096   // BearSSL buffers (ESP8266 only, RAM is limited there)
#endif
#ifndef UPDATE_PULL_TLS_TX_BUFFER
#define UPDATE_PULL_TLS_TX_BUFFER 1024
#endif
#ifndef UPDATE_PULL_CHUNK_SIZE
#define UPDATE_PULL_CHUNK_SIZE    0      // https: bytes asked per Range request, 0 = whole file in one request
#endif

// ─── WEB_UPLOAD ──────────────────────────────────────────────────────────────────────────────────────────────────────
#ifndef UPDATE_WEB_UPLOAD_PATH
#define UPDATE_WEB_UPLOAD_PATH    "/update"  // POST multipart/form-data, one .bin file
#endif
#ifndef UPDATE_WEB_RESTART_DELAY_MS
#define UPDATE_WEB_RESTART_DELAY_MS 1500     // leaves time to send the HTTP answer before rebooting
#endif

// ─── Logging ─────────────────────────────────────────────────────────────────────────────────────────────────────────
// Uses the project's Logger when there is one, Serial otherwise.
#if __has_include("Logger.h")
  #include "Logger.h"
  #define UPDATE_LOG_INFO(msg)  Logger::info(msg)
  #define UPDATE_LOG_ERROR(msg) Logger::error(msg)
#else
  #include <Arduino.h>
  #define UPDATE_LOG_INFO(msg)  Serial.println(String("[INFO] ")  + (msg))
  #define UPDATE_LOG_ERROR(msg) Serial.println(String("[ERROR] ") + (msg))
#endif

#endif
