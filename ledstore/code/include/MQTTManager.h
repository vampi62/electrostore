#ifndef MQTT_MANAGER_H
#define MQTT_MANAGER_H

#include <Arduino.h>
#if defined(ESP32)
  #include <WiFi.h> // Use the WiFi library for ESP32
  #include <WiFiClientSecure.h>
#elif defined(ESP8266)
  #include <ESP8266WiFi.h> // Use the ESP8266WiFi library for ESP8266
  #include <WiFiClientSecureBearSSL.h>
#else
  #error "board not supported"
#endif
#include <PubSubClient.h>
#include "WiFiManager.h"
#include <functional>
#include "config.h"
#include "update/UpdateConfig.h"
#include <ArduinoJson.h>

class MQTTManager {
private:
    WiFiClient   wifiClient;       // plain MQTT
#if defined(ESP32)
    WiFiClientSecure secureClient; // MQTT over TLS
#else
    BearSSL::WiFiClientSecure secureClient;
    BearSSL::X509List* trustAnchors = nullptr;
#endif
    WiFiManager* wifiManager;
    PubSubClient mqttClient;

    static MQTTManager* _instance;

    String mqttServer;
    int    mqttPort;
    String mqttUser;
    String mqttPassword;
    bool   mqttTls;      // true = MQTT over TLS (optional, e.g. when a reverse proxy terminates TLS)
    String mqttCa;       // optional custom CA certificate (PEM); empty = built-in default root
    String mqttNtp;         // NTP server set by the user; empty = DHCP, else defaults
    String dhcpNtpServer;   // NTP server offered by DHCP, kept because configTime() overwrites it
    String activeNtpServer; // lwIP only keeps a pointer to the name given to configTime()
    bool   ntpStarted = false;
    String mqttTopic;    // "<topic>"
    String topicBase;    // "electrostore/<topic>"
    String ledsTopic;    // "electrostore/<topic>/leds"
    String statusTopic;  // "electrostore/<topic>/status"
#if UPDATE_ENABLE_HTTP_PULL
    String updateTopic;  // "electrostore/<topic>/update" (firmware update commands)
#endif
    String sessionName;  // "<prefix><MAC>"
    unsigned long   _lastReconnectAttempt;

    using MessageCallback = std::function<void(const String& topic, const JsonDocument& payload)>;
    MessageCallback messageCallback;
    static void staticCallback(char* topic, uint8_t* payload, unsigned int length);

    // Selects the plain or TLS client according to mqttTls and loads the trust anchor.
    void applyTransport();
    // TLS needs a valid clock to check the certificate validity dates.
    bool isTimeSynced() const;
    // Starts SNTP with the configured, DHCP or default server. Requires the WiFi connection.
    void startTimeSync();
public:
    explicit MQTTManager(WiFiManager* wm);

    // Must be called before the WiFi connection: the NTP server offered by DHCP is only kept if requested
    // before the lease is obtained.
    void prepareTimeSource();

    // Initializes the connection. Returns true if the first connection succeeds.
    bool begin();
    bool connectToMQTT(const String& server, int port,
                       const String& user, const String& password,
                       const String& topic, const String& clientPrefix);

    void handleConnection();

    bool publish(const String& subtopic, const String& payload, bool retained = false);

    bool isConnected();

    // Used by the firmware update (the HTTPS download reuses the MQTT trust anchor and NTP settings).
    // PEM of the CA to validate the update server: custom CA if one was saved, else the built-in default root.
    const char* getCaPem() const;
    // Starts SNTP if needed and waits (blocking) until the clock is valid or the timeout expires.
    bool waitForTimeSync(unsigned long timeoutMs);
    // Closes the MQTT session cleanly to free memory before a TLS firmware download (the loop reconnects afterwards).
    void disconnectForUpdate();

    void setCallback(MessageCallback cb);

    void saveCredentials(const String& server, int port,
                         const String& user, const String& password,
                         const String& topic, bool tls, const String& caPem, const String& ntpServer);
    bool loadCredentials();

    String getServer()    const { return mqttServer; }
    int    getPort()      const { return mqttPort; }
    String getUser()      const { return mqttUser; }
    bool   hasPassword()  const { return mqttPassword.length() > 0; }
    bool   getTls()       const { return mqttTls; }
    String getCa()        const { return mqttCa; }
    String getNtpServer() const { return mqttNtp; }
    String getRawTopic()  const {
        String prefix = String(MQTT_BASE_TOPIC) + "/";
        return topicBase.startsWith(prefix) ? topicBase.substring(prefix.length()) : topicBase;
    }
};

#endif
