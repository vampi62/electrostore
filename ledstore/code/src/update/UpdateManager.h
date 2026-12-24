#ifndef UPDATE_MANAGER_H
#define UPDATE_MANAGER_H

#include <Arduino.h>
#include <functional>
#include "UpdateConfig.h"

enum class UpdateState : uint8_t {
    Idle,       // nothing happened since boot
    Receiving,  // an update is being received / written
    Success,    // the last update was installed (the device is about to restart)
    Failed      // the last update failed, see UpdateManager::lastError()
};

class UpdateManager;

// Base class of the update methods (UpdateArduinoOTA, UpdateHttpPull, UpdateWebUpload, ...).
// A method registers itself in the manager it is built with: the manager then calls its begin() and handle().
// Declare the methods AFTER the manager in the same file, so the manager exists when they register.
class UpdateMethod {
public:
    explicit UpdateMethod(UpdateManager& manager);
    virtual ~UpdateMethod() {}
    UpdateMethod(const UpdateMethod&) = delete;
    UpdateMethod& operator=(const UpdateMethod&) = delete;

    virtual const char* name() const = 0;   // stable identifier, e.g. "web-upload"
    virtual void begin() {}                 // once, after the network is up
    virtual void handle() {}                // every loop()

protected:
    UpdateManager& core;
};

// Central part of the firmware update: everything the methods have in common, and nothing specific to one of them.
//   - one update at a time, whatever the method (the flash can only be written by one source)
//   - shared status (state, method, progress, last error) for the web page, the status JSON or a status LED
//   - thin wrapper over the ESP32 / ESP8266 flash writer
//   - deferred restart, so a method can answer its client before the device reboots
//
// A method follows this sequence:  tryAcquire() -> beginFlash() -> writeFlash()... (+ setProgress()) -> endFlash()
// -> release(true) -> scheduleRestart(), or abortFlash() -> release(false, reason) on any failure.
// (a method that does not write the flash itself, like ArduinoOTA, only uses tryAcquire / setProgress / release)
class UpdateManager {
public:
    using StateCallback = std::function<void(UpdateState)>;

    UpdateManager() {}
    UpdateManager(const UpdateManager&) = delete;
    UpdateManager& operator=(const UpdateManager&) = delete;

    // Starts every registered method.
    void begin();
    // Call in loop(): runs the methods, delivers state events and performs a scheduled restart.
    void handle();

    // Called when the state changes (an update starts, succeeds or fails). Always called from loop(), never from a
    // network task, so it can safely drive an LED strip or a display.
    void onStateChange(StateCallback cb) { _stateCallback = cb; }
    // Delivers a pending state event now. Only for a method that blocks loop() for a long time and wants the
    // application to react before: call it from loop() context only.
    void flushEvents();

    // ── bookkeeping, used by the methods ────────────────────────────────────────────────────────────────────────────
    // Claims the flash for `method`. Returns false if an update is already running (or a restart is scheduled).
    bool tryAcquire(const char* method);
    void setProgress(uint8_t percent);
    // Ends the update claimed by tryAcquire(): success or failure (with the reason, logged and kept for lastError()).
    void release(bool success, const String& error = "");

    // ── flash writer (Update on ESP32, Updater on ESP8266) ──────────────────────────────────────────────────────────
    // `size` is the number of bytes announced for the image (an upper bound is fine for endFlash(), not for the
    // ESP8266 where it also decides where the image is stored).
    bool beginFlash(uint32_t size);
    bool writeFlash(const uint8_t* data, size_t len);
    // Commits the image: it will be booted at the next restart.
    bool endFlash();
    // Cancels without committing. On ESP8266 this relies on the image being incomplete (fewer bytes written than the
    // size given to beginFlash()), the Updater has no real abort.
    void abortFlash();
    // Readable reason of the last flash writer error.
    String flashError();

    // Restarts the device in `delayMs` (done by handle()). No new update is accepted from then on.
    void scheduleRestart(unsigned long delayMs);
    bool isRestartScheduled() const { return _restartScheduled; }

    // ── status ──────────────────────────────────────────────────────────────────────────────────────────────────────
    UpdateState state()     const { return _state; }
    bool        busy()      const { return _state == UpdateState::Receiving; }
    const char* method()    const { return _method; }      // method of the current / last update, "" before any
    uint8_t     progress()  const { return _progress; }
    const char* lastError() const { return _lastError; }   // "" when the last update did not fail
    static const char* stateName(UpdateState state);       // "idle", "receiving", "success", "failed"

private:
    friend class UpdateMethod;
    void add(UpdateMethod* method);

    UpdateMethod* _methods[UPDATE_MAX_METHODS] = {};
    uint8_t       _count = 0;

    // Written from the network task (web upload) and read from loop(): volatile, strings kept in a fixed buffer.
    volatile UpdateState _state = UpdateState::Idle;
    volatile uint8_t     _progress = 0;
    const char* volatile _method = "";
    char                 _lastError[UPDATE_ERROR_MAX_LENGTH] = "";

    UpdateState   _notified = UpdateState::Idle;
    StateCallback _stateCallback;

    bool          _restartScheduled = false;
    unsigned long _restartAt = 0;
};

#endif
