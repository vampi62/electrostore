#include "UpdateManager.h"

#if defined(ESP32)
  #include <Update.h>
  // The web upload runs in the network task, the other methods in the loop task (another core): claiming the flash
  // must be atomic.
  static portMUX_TYPE updateMux = portMUX_INITIALIZER_UNLOCKED;
  #define UPDATE_LOCK()   portENTER_CRITICAL(&updateMux)
  #define UPDATE_UNLOCK() portEXIT_CRITICAL(&updateMux)
#elif defined(ESP8266)
  #include <Updater.h>
  // Single core, cooperative: nothing can interrupt the few instructions that need protecting.
  #define UPDATE_LOCK()
  #define UPDATE_UNLOCK()
#else
  #error "board not supported"
#endif

UpdateMethod::UpdateMethod(UpdateManager& manager) : core(manager) {
    manager.add(this);
}

void UpdateManager::add(UpdateMethod* method) {
    if (_count >= UPDATE_MAX_METHODS) {
        UPDATE_LOG_ERROR("Firmware update: too many methods, raise UPDATE_MAX_METHODS");
        return;
    }
    _methods[_count++] = method;
}

void UpdateManager::begin() {
    for (uint8_t i = 0; i < _count; i++) {
        _methods[i]->begin();
    }
}

void UpdateManager::handle() {
    for (uint8_t i = 0; i < _count; i++) {
        _methods[i]->handle();
    }
    flushEvents();
    if (_restartScheduled && (long)(millis() - _restartAt) >= 0) {
        UPDATE_LOG_INFO("Firmware update: restarting...");
        delay(50);
        ESP.restart();
    }
}

void UpdateManager::flushEvents() {
    UpdateState current = _state;
    if (current == _notified) return;
    _notified = current;
    if (_stateCallback) _stateCallback(current);
}

bool UpdateManager::tryAcquire(const char* method) {
    bool acquired = false;
    UPDATE_LOCK();
    if (_state != UpdateState::Receiving && !_restartScheduled) {
        _state    = UpdateState::Receiving;
        _method   = method;
        _progress = 0;
        _lastError[0] = '\0';
        acquired  = true;
    }
    UPDATE_UNLOCK();
    if (acquired) UPDATE_LOG_INFO(String("Firmware update started (") + method + ")");
    return acquired;
}

void UpdateManager::setProgress(uint8_t percent) {
    _progress = percent > 100 ? 100 : percent;
}

void UpdateManager::release(bool success, const String& error) {
    if (success) {
        _progress = 100;
        UPDATE_LOG_INFO(String("Firmware update installed (") + _method + ")");
    } else {
        snprintf(_lastError, sizeof(_lastError), "%s", error.c_str());
        UPDATE_LOG_ERROR(String("Firmware update failed (") + _method + "): " + error);
    }
    // Last: the state is what other tasks look at to know the flash is free again.
    _state = success ? UpdateState::Success : UpdateState::Failed;
}

bool UpdateManager::beginFlash(uint32_t size) {
#if defined(ESP32)
    return Update.begin(size, U_FLASH);
#else
    return Update.begin(size);
#endif
}

bool UpdateManager::writeFlash(const uint8_t* data, size_t len) {
    return Update.write(const_cast<uint8_t*>(data), len) == len;
}

bool UpdateManager::endFlash() {
    return Update.end(true) && Update.isFinished();
}

void UpdateManager::abortFlash() {
#if defined(ESP32)
    Update.abort();
#else
    Update.end(false);
#endif
}

String UpdateManager::flashError() {
    switch (Update.getError()) {
#ifdef UPDATE_ERROR_SPACE
        case UPDATE_ERROR_SPACE:        return "not enough space for this firmware";
#endif
#ifdef UPDATE_ERROR_MAGIC_BYTE
        case UPDATE_ERROR_MAGIC_BYTE:   return "not a valid firmware image (wrong magic byte)";
#endif
#ifdef UPDATE_ERROR_FLASH_CONFIG
        case UPDATE_ERROR_FLASH_CONFIG: return "firmware built for a different flash size";
#endif
        default: return "flash error " + String(Update.getError());
    }
}

void UpdateManager::scheduleRestart(unsigned long delayMs) {
    _restartAt = millis() + delayMs;
    _restartScheduled = true;
}

const char* UpdateManager::stateName(UpdateState state) {
    switch (state) {
        case UpdateState::Receiving: return "receiving";
        case UpdateState::Success:   return "success";
        case UpdateState::Failed:    return "failed";
        default:                     return "idle";
    }
}
