#ifndef FIRMWARE_UPDATER_H
#define FIRMWARE_UPDATER_H

#include <Arduino.h>
#include <ArduinoJson.h>
#include <functional>

class MQTTManager;

// Remote firmware update commanded by the API through MQTT (electrostore/<topic>/update).
//
// Payload: {"version":"1.3.0","sha256":"<64 hex>","size":123456,"url":"https://api/.../ota?store=1&code=..."}
//
// The MQTT callback only validates and stores the request (schedule): the download itself is blocking and runs from
// loop() (handle). The binary is streamed to the flash while its SHA-256 is computed; it is only committed
// (Update.end) when size and hash match the ones announced in the MQTT command, otherwise the running firmware is left
// untouched.
class FirmwareUpdater {
public:
    using StartCallback = std::function<void()>;

    explicit FirmwareUpdater(MQTTManager* mqtt);

    // Validates a command received on the update topic. Returns false (and logs why) if it is rejected.
    bool schedule(const JsonDocument& payload);

    // Call in loop(): runs a scheduled update. On success the ESP restarts and never returns.
    void handle();

    // Called right before the (blocking) download starts, e.g. to light a status LED.
    void onStart(StartCallback cb) { startCallback = cb; }

    bool   isPending()  const { return pending; }
    String getLastError() const { return lastError; }

private:
    MQTTManager* mqttManager;
    StartCallback startCallback;

    bool     pending = false;
    bool     running = false;
    String   version;
    String   sha256;
    String   url;
    uint32_t size = 0;
    String   lastError;

    bool download();
    bool fail(const String& reason);
};

#endif
