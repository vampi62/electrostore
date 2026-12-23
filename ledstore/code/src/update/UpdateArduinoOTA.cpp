#include "UpdateArduinoOTA.h"

#if UPDATE_ENABLE_ARDUINO_OTA

void UpdateArduinoOTA::begin() {
    ArduinoOTA.setHostname(UPDATE_OTA_HOSTNAME);
    ArduinoOTA.setPort(UPDATE_OTA_PORT);
    if (strlen(UPDATE_OTA_PASSWORD) > 0) {
        setPassword(UPDATE_OTA_PASSWORD);
    }

    ArduinoOTA.onStart([this]() {
        _updating = true;
        // handle() does not answer ArduinoOTA while another method is receiving, so this cannot fail in practice.
        core.tryAcquire(name());
        // ArduinoOTA.handle() keeps control until the transfer is over: tell the application now (we are in loop()).
        core.flushEvents();
    });

    ArduinoOTA.onProgress([this](unsigned int progress, unsigned int total) {
        if (total > 0) core.setProgress((uint8_t)((uint64_t)progress * 100 / total));
    });

    ArduinoOTA.onEnd([this]() {
        _updating = false;
        core.release(true);
        // ArduinoOTA restarts the device by itself.
    });

    ArduinoOTA.onError([this](ota_error_t error) {
        String msg = "ArduinoOTA error " + String(error);
        if      (error == OTA_AUTH_ERROR)    msg += " (auth failed)";
        else if (error == OTA_BEGIN_ERROR)   msg += " (begin failed)";
        else if (error == OTA_CONNECT_ERROR) msg += " (connect failed)";
        else if (error == OTA_RECEIVE_ERROR) msg += " (receive failed)";
        else if (error == OTA_END_ERROR)     msg += " (end failed)";
        // An auth / connect error happens before the transfer starts: nothing was claimed, so only log it.
        if (_updating) {
            _updating = false;
            core.release(false, msg);
        } else {
            UPDATE_LOG_ERROR(msg);
        }
    });

    ArduinoOTA.begin();
    UPDATE_LOG_INFO("ArduinoOTA ready: hostname " + String(UPDATE_OTA_HOSTNAME) + ", port " + String(UPDATE_OTA_PORT));
}

void UpdateArduinoOTA::setPassword(const String& password) {
    ArduinoOTA.setPassword(password.c_str());
    UPDATE_LOG_INFO("ArduinoOTA: password set");
}

void UpdateArduinoOTA::handle() {
    if (!_windowOpen) return;

    if (!_updating && (millis() - _windowStart >= _windowDuration)) {
        _windowOpen = false;
        UPDATE_LOG_INFO("ArduinoOTA: window closed");
        return;
    }
    // The flash is being written by another method: leave the invitation unanswered.
    if (!_updating && core.busy()) return;

    ArduinoOTA.handle();
}

void UpdateArduinoOTA::openWindow(unsigned long durationMs) {
    if (durationMs == 0) {
        _windowOpen = false;
        UPDATE_LOG_INFO("ArduinoOTA: window closed");
        return;
    }
    _windowOpen     = true;
    _windowStart    = millis();
    _windowDuration = durationMs;
    UPDATE_LOG_INFO("ArduinoOTA: window opened for " + String(durationMs / 1000) + "s");
}

unsigned long UpdateArduinoOTA::getRemainingSeconds() const {
    if (!_windowOpen) return 0;
    unsigned long elapsed = millis() - _windowStart;
    return (elapsed >= _windowDuration) ? 0 : (_windowDuration - elapsed) / 1000;
}

#endif // UPDATE_ENABLE_ARDUINO_OTA
