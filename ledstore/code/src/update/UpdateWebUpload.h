#ifndef UPDATE_WEB_UPLOAD_H
#define UPDATE_WEB_UPLOAD_H

#include "UpdateConfig.h"

#if UPDATE_ENABLE_WEB_UPLOAD

#include <Arduino.h>
#include <ESPAsyncWebServer.h>
#include <functional>
#include "UpdateManager.h"

// Firmware (.bin) uploaded from a browser (or curl) to the project's AsyncWebServer. The file is streamed straight to
// the flash, chunk by chunk, and the device restarts once it is committed.
//
// This class only provides the endpoint (POST UPDATE_WEB_UPLOAD_PATH, multipart/form-data with one .bin file). The
// page holding the upload form belongs to the web server of the project, which also knows how users authenticate.
//
//   curl -u user:pass -F "firmware=@firmware.bin" http://<ip>/update
class UpdateWebUpload : public UpdateMethod {
public:
    // Tells if the request may update the firmware. It is called once per upload, from the middle of the request, so
    // it must NOT send any response (use request->authenticate(), not requestAuthentication()).
    using AuthCheck = std::function<bool(AsyncWebServerRequest*)>;

    explicit UpdateWebUpload(UpdateManager& manager) : UpdateMethod(manager) {}

    const char* name() const override { return "web-upload"; }

    // Registers the endpoint on `server`. Without `isAuthorized`, anybody who can reach the server can flash it.
    void attach(AsyncWebServer& server, AuthCheck isAuthorized = nullptr, const char* path = UPDATE_WEB_UPLOAD_PATH);

private:
    struct Upload;   // state of one request, kept in AsyncWebServerRequest::_tempObject

    AuthCheck              _isAuthorized;
    AsyncWebServerRequest* _active = nullptr;   // request currently writing the flash

    void onChunk(AsyncWebServerRequest* request, const String& filename, size_t index, uint8_t* data, size_t len, bool final);
    void onComplete(AsyncWebServerRequest* request);
    void startUpload(AsyncWebServerRequest* request, Upload* upload, const String& filename);
    void reject(Upload* upload, int code, const String& message);
    void abortUpload(Upload* upload, int code, const String& message);
    void sendResult(AsyncWebServerRequest* request, int code, const String& message);
};

#endif // UPDATE_ENABLE_WEB_UPLOAD
#endif
