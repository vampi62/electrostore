#ifndef UPDATE_ARDUINO_OTA_H
#define UPDATE_ARDUINO_OTA_H

#include "UpdateConfig.h"

#if UPDATE_ENABLE_ARDUINO_OTA

#include <Arduino.h>
#include <ArduinoOTA.h>
#include "UpdateManager.h"

// Firmware pushed from PlatformIO / Arduino IDE (upload_protocol = espota).
// ArduinoOTA only answers while an "OTA window" is open: the application opens it (e.g. from a web page button), it
// closes by itself after UPDATE_OTA_WINDOW_MS.
class UpdateArduinoOTA : public UpdateMethod {
public:
    explicit UpdateArduinoOTA(UpdateManager& manager) : UpdateMethod(manager) {}

    const char* name() const override { return "arduino-ota"; }
    void begin() override;
    void handle() override;

    void setPassword(const String& password);

    // Opens the window for `durationMs`, or closes it with 0.
    void openWindow(unsigned long durationMs = UPDATE_OTA_WINDOW_MS);
    bool isWindowOpen() const { return _windowOpen; }
    unsigned long getRemainingSeconds() const;

private:
    bool          _updating       = false;
    bool          _windowOpen     = false;
    unsigned long _windowStart    = 0;
    unsigned long _windowDuration = 0;
};

#endif // UPDATE_ENABLE_ARDUINO_OTA
#endif
