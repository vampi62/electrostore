#include "UpdateWebUpload.h"

#if UPDATE_ENABLE_WEB_UPLOAD

#include <ArduinoJson.h>
#if defined(ESP8266)
  #include <Updater.h>
#endif

// State of one upload request. Allocated with calloc(): the web server frees _tempObject with free().
struct UpdateWebUpload::Upload {
    bool     started;    // this request owns the flash
    bool     done;       // image fully written and committed
    int      code;       // HTTP status to answer when it did not succeed
    uint32_t announced;  // size handed to the flash writer (an upper bound of the file size)
    char     message[UPDATE_ERROR_MAX_LENGTH];
};

// A .bin.gz is accepted on ESP8266 only (its bootloader decompresses it).
static bool hasBinExtension(const String& filename) {
    String lower = filename;
    lower.toLowerCase();
#if defined(ESP8266)
    if (lower.endsWith(".bin.gz")) return true;
#endif
    return lower.endsWith(".bin");
}

void UpdateWebUpload::attach(AsyncWebServer& server, AuthCheck isAuthorized, const char* path) {
    _isAuthorized = isAuthorized;
    server.on(path, HTTP_POST,
        [this](AsyncWebServerRequest* request) {
            onComplete(request);
        },
        [this](AsyncWebServerRequest* request, const String& filename, size_t index, uint8_t* data, size_t len, bool final) {
            onChunk(request, filename, index, data, len, final);
        });
}

// Refuses an upload before anything was claimed: the state of a running update (if any) is left alone.
void UpdateWebUpload::reject(Upload* upload, int code, const String& message) {
    upload->code = code;
    snprintf(upload->message, sizeof(upload->message), "%s", message.c_str());
}

// Stops an upload that already owns the flash.
void UpdateWebUpload::abortUpload(Upload* upload, int code, const String& message) {
    core.abortFlash();
    upload->started = false;
    _active = nullptr;
    reject(upload, code, message);
    core.release(false, message);
}

void UpdateWebUpload::startUpload(AsyncWebServerRequest* request, Upload* upload, const String& filename) {
    if (_isAuthorized && !_isAuthorized(request)) {
        return reject(upload, 401, "Authentication required");
    }
    if (!hasBinExtension(filename)) {
        return reject(upload, 400, "The file must be a .bin firmware");
    }
    // The request length is the file plus a few hundred bytes of multipart framing: a safe upper bound.
    size_t total = request->contentLength();
    if (total == 0) {
        return reject(upload, 400, "Empty upload");
    }
    if (!core.tryAcquire(name())) {
        return reject(upload, 409, "Another update is already in progress");
    }
#if defined(ESP8266)
    // Written from the web server callbacks, where the Updater must not yield (it would crash).
    Update.runAsync(true);
#endif
    if (!core.beginFlash(total)) {
        String reason = core.flashError();
        core.release(false, reason);
        return reject(upload, 400, "Cannot start the update: " + reason);
    }
    upload->started   = true;
    upload->announced = total;
    _active = request;
    // A browser that gives up halfway: free the flash writer instead of staying "in progress" forever.
    request->onDisconnect([this, request, upload]() {
        if (_active == request && upload->started) {
            abortUpload(upload, 400, "Connection lost during the upload");
        }
    });
}

void UpdateWebUpload::onChunk(AsyncWebServerRequest* request, const String& filename, size_t index, uint8_t* data, size_t len, bool final) {
    Upload* upload = (Upload*)request->_tempObject;
    if (index == 0 && !upload) {
        upload = (Upload*)calloc(1, sizeof(Upload));
        if (!upload) return;   // out of memory: onComplete() answers "no file"
        request->_tempObject = upload;
        startUpload(request, upload, filename);
    }
    if (!upload || !upload->started) return;   // rejected: the rest of the body is ignored

    if (len > 0) {
        if (!core.writeFlash(data, len)) {
            abortUpload(upload, 400, "Flash write failed: " + core.flashError());
            return;
        }
        // Never 100% before the image is committed.
        uint64_t percent = (uint64_t)(index + len) * 100 / upload->announced;
        core.setProgress(percent > 99 ? 99 : (uint8_t)percent);
    }

    if (final) {
        if (!core.endFlash()) {
            abortUpload(upload, 400, "Firmware rejected: " + core.flashError());
            return;
        }
        upload->started = false;
        upload->done    = true;
        _active = nullptr;
        core.release(true);
        // Not tied to the answer below: the device restarts even if the browser has already gone.
        core.scheduleRestart(UPDATE_WEB_RESTART_DELAY_MS);
    }
}

void UpdateWebUpload::sendResult(AsyncWebServerRequest* request, int code, const String& message) {
    StaticJsonDocument<192> doc;
    doc["status"] = (code == 200) ? "ok" : "error";
    doc["msg"]    = message;
    String out;
    serializeJson(doc, out);
    request->send(code, "application/json", out);
}

void UpdateWebUpload::onComplete(AsyncWebServerRequest* request) {
    Upload* upload = (Upload*)request->_tempObject;
    if (!upload) {
        return sendResult(request, 400, "No firmware file received");
    }
    if (upload->done) {
        return sendResult(request, 200, "Firmware installed, restarting...");
    }
    if (upload->started) {
        // The body ended without the end of the file: truncated upload.
        abortUpload(upload, 400, "Upload incomplete");
    }
    if (upload->code == 401) {
        request->requestAuthentication();
        return;
    }
    sendResult(request, upload->code ? upload->code : 400, upload->message);
}

#endif // UPDATE_ENABLE_WEB_UPLOAD
