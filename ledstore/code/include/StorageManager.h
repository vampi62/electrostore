#ifndef STORAGE_MANAGER_H
#define STORAGE_MANAGER_H

#include <LittleFS.h>
#include <ArduinoJson.h>

class StorageManager {
private:
    static bool saveJson(const String& filePath, const JsonDocument& doc);
    static bool loadJson(const String& filePath, JsonDocument& doc);
public:
    static bool begin();
    static bool saveConfig(const String& ssid, const String& password);
    static bool loadConfig(String& ssid, String& password);
    static bool saveAuth(const String& user, const String& password);
    static bool loadAuth(String& user, String& password);
    static bool saveMQTTConfig(const String& server, int port, const String& user, const String& password, const String& topic, bool tls, const String& ntpServer);
    static bool loadMQTTConfig(String& server, int& port, String& user, String& password, String& topic, bool& tls, String& ntpServer);
    // Optional custom CA certificate (PEM) used to verify the broker when TLS is enabled. Empty = built-in default root.
    static bool saveMQTTCa(const String& caPem);
    static bool loadMQTTCa(String& caPem);
};

#endif