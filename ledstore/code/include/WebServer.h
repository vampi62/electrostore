#ifndef WEB_SERVER_H
#define WEB_SERVER_H

#include <ESPAsyncWebServer.h>
#include "WiFiManager.h"
#include "MQTTManager.h"
#include "update/FirmwareUpdate.h"

#include "StorageManager.h"

class WebServer {
private:
    AsyncWebServer* server;
    WiFiManager* wifiManager;
    MQTTManager* mqttManager;
    UpdateManager* updater;
#if UPDATE_ENABLE_ARDUINO_OTA
    UpdateArduinoOTA* updateOta = nullptr;
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
    UpdateWebUpload* updateUpload = nullptr;
#endif
    String espUser;
    String espPassword;

    // Checks the credentials without answering: usable from the middle of a request (upload).
    bool isAuthorized(AsyncWebServerRequest *request);
    // Same, and asks the client for credentials when they are missing.
    bool authenticate(AsyncWebServerRequest *request);
    void setupRoutes();

    void handleRoot(AsyncWebServerRequest *request);
    void handleStatus(AsyncWebServerRequest *request);

    void handleWiFiPage(AsyncWebServerRequest *request);
    void handleSaveWiFi(AsyncWebServerRequest *request);

    void handleAuthPage(AsyncWebServerRequest *request);
    void handleSaveAuth(AsyncWebServerRequest *request);

    void handleUpdatePage(AsyncWebServerRequest *request);
#if UPDATE_ENABLE_ARDUINO_OTA
    void handleOpenOtaWindow(AsyncWebServerRequest *request);
#endif

    void handleMQTTPage(AsyncWebServerRequest *request);
    void handleSaveMQTT(AsyncWebServerRequest *request);

    void handleSendStyle(AsyncWebServerRequest *request);
    void handleSendJS(AsyncWebServerRequest *request);

    void handleNotFound(AsyncWebServerRequest *request);
public:
    explicit WebServer(WiFiManager* wm, MQTTManager* mm, UpdateManager* um);
    ~WebServer();
    WebServer(const WebServer&) = delete;
    WebServer& operator=(const WebServer&) = delete;

    // The update methods that have a web part (page section, endpoint). Call before begin().
#if UPDATE_ENABLE_ARDUINO_OTA
    void attachUpdate(UpdateArduinoOTA* method) { updateOta = method; }
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
    void attachUpdate(UpdateWebUpload* method) { updateUpload = method; }
#endif

    void begin();
    void stop();

    void getCredentials(String& user, String& password) const {
        user = espUser;
        password = espPassword;
    }
};

#endif