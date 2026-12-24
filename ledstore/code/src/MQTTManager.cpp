#include "MQTTManager.h"
#include "StorageManager.h"
#include "Logger.h"
#include "MQTTTrustAnchor.h"
#include <time.h>
#include <lwip/apps/sntp.h>

MQTTManager* MQTTManager::_instance = nullptr;

MQTTManager::MQTTManager(WiFiManager* wm) : wifiManager(wm)
, mqttClient(wifiClient), mqttPort(MQTT_DEFAULT_PORT), mqttTls(false), _lastReconnectAttempt(0) {
    // PubSubClient's default packet size is 256 bytes: too small for LED batches and firmware update commands.
    mqttClient.setBufferSize(MQTT_BUFFER_SIZE);
}

bool MQTTManager::begin() {
    _instance = this;
    // Attempt to load credentials
    if (loadCredentials()) {
        Logger::info("MQTT credentials found, attempting to connect...");
        applyTransport();
        mqttClient.setServer(mqttServer.c_str(), mqttPort);
        mqttClient.setCallback(staticCallback);
        if (wifiManager->isConnected() && wifiManager->getCurrentMode() == WIFI_CONN_CLIENT) {
            if (connectToMQTT(mqttServer, mqttPort, mqttUser, mqttPassword, mqttTopic, sessionName)) {
                return true;
            }
        }
    }
    return false;
}

bool MQTTManager::isTimeSynced() const {
    return time(nullptr) > (time_t)MQTT_MIN_VALID_EPOCH;
}

void MQTTManager::prepareTimeSource() {
    loadCredentials();
    // Accept the NTP server offered by DHCP (option 42) unless the user configured one.
    sntp_servermode_dhcp(mqttNtp.isEmpty() ? 1 : 0);
}

void MQTTManager::startTimeSync() {
    // A server set by DHCP has an address but no name (ours are set by name).
    const ip_addr_t* dhcpAddress = sntp_getserver(0);
    if (sntp_getservername(0) == nullptr && dhcpAddress != nullptr && !ip_addr_isany(dhcpAddress)) {
        dhcpNtpServer = ipaddr_ntoa(dhcpAddress);
    }

    // Stop SNTP and empty its server list before replacing the string it points to.
    sntp_stop();
    for (uint8_t i = 0; i < SNTP_MAX_SERVERS; i++) {
        sntp_setserver(i, nullptr);
    }

    const bool useDhcp = mqttNtp.isEmpty() && !dhcpNtpServer.isEmpty();
    // A DHCP lease renewal must not replace a configured or default server.
    sntp_servermode_dhcp(useDhcp ? 1 : 0);

    if (!mqttNtp.isEmpty()) {
        // Explicit choice of the user: no public fallback.
        activeNtpServer = mqttNtp;
        configTime(0, 0, activeNtpServer.c_str());
        Logger::info("NTP server (settings): " + activeNtpServer);
    } else if (useDhcp) {
        activeNtpServer = dhcpNtpServer;
        configTime(0, 0, activeNtpServer.c_str(), MQTT_NTP_SERVER_1, MQTT_NTP_SERVER_2);
        Logger::info("NTP server (DHCP): " + activeNtpServer);
    } else {
        configTime(0, 0, MQTT_NTP_SERVER_1, MQTT_NTP_SERVER_2);
        Logger::info("NTP servers (default): " MQTT_NTP_SERVER_1 ", " MQTT_NTP_SERVER_2);
    }
    ntpStarted = true;
}

void MQTTManager::applyTransport() {
    ntpStarted = false; // the NTP server may have changed
    if (mqttClient.connected()) {
        mqttClient.disconnect();
    }
    if (!mqttTls) {
        mqttClient.setClient(wifiClient);
        return;
    }
    const char* pem = mqttCa.isEmpty() ? MQTT_DEFAULT_ROOT_CA : mqttCa.c_str();
#if defined(ESP32)
    // setCACert keeps the pointer: mqttCa must not change while connected (it is only replaced in saveCredentials,
    // which disconnects first).
    secureClient.setCACert(pem);
#else
    delete trustAnchors;
    trustAnchors = new BearSSL::X509List(pem);
    secureClient.setTrustAnchors(trustAnchors);
    secureClient.setBufferSizes(MQTT_TLS_RX_BUFFER, MQTT_TLS_TX_BUFFER);
#endif
    mqttClient.setClient(secureClient);
    Logger::info(String("MQTT over TLS enabled, trust anchor: ") + (mqttCa.isEmpty() ? "built-in (Let's Encrypt ISRG Root X1)" : "custom CA"));
}

bool MQTTManager::connectToMQTT(const String& server, int port,
                       const String& user, const String& password,
                       const String& topic, const String& clientPrefix) {
    Logger::info("MQTT connection " + server + ":" + String(port) + (mqttTls ? " (TLS)" : "") + "...");
    if (mqttTls) {
        if (!ntpStarted) {
            startTimeSync();
        }
        if (!isTimeSynced()) {
            // The certificate dates cannot be checked without a clock: retry at the next reconnection attempt.
            Logger::warning("MQTT TLS: waiting for NTP time synchronisation");
            return false;
        }
#if defined(ESP8266)
        secureClient.setX509Time(time(nullptr));
        // The handshake needs about 20 KB of heap: logged to diagnose out of memory restarts.
        Logger::info("Free heap before TLS: " + String(ESP.getFreeHeap()) +
                     ", largest block: " + String(ESP.getMaxFreeBlockSize()));
#endif
    }
    String mac = wifiManager->getMACAddress();
    mac.replace(":", "");
    sessionName = clientPrefix + mac;
    topicBase   = String(MQTT_BASE_TOPIC) + "/" + topic;
    ledsTopic = topicBase + "/leds";
    statusTopic = topicBase + "/status";
#if UPDATE_ENABLE_HTTP_PULL
    updateTopic = topicBase + "/" + UPDATE_MQTT_SUBTOPIC;
#endif

    bool connected = mqttClient.connect(
        sessionName.c_str(),
        mqttUser.c_str(),
        mqttPassword.c_str(),
        statusTopic.c_str(),   // LWT topic
        1,                     // LWT QoS
        true,                  // LWT retained
        "offline"              // LWT message
    );

    if (connected) {
        mqttClient.subscribe(ledsTopic.c_str(), 1); // Subscribe to the LEDs topic with QoS 1
        String subscribed = ledsTopic;
#if UPDATE_ENABLE_HTTP_PULL
        mqttClient.subscribe(updateTopic.c_str(), 1);
        subscribed += ", " + updateTopic;
#endif
        // The online status carries the running firmware version and platform so the server can record them.
        // (the Last Will stays the plain string "offline")
        StaticJsonDocument<128> statusDoc;
        statusDoc["status"]   = "online";
        statusDoc["version"]  = VERSION;
        statusDoc["platform"] = FIRMWARE_PLATFORM;
        String statusPayload;
        serializeJson(statusDoc, statusPayload);
        publish("status", statusPayload, true);
        Logger::info("MQTT connected, subscribed to: " + subscribed);
        return true;
    }

    Logger::error("MQTT connection failed, rc=" + String(mqttClient.state()));
#if defined(ESP8266)
    if (mqttTls) {
        char sslError[80] = "";
        int code = secureClient.getLastSSLError(sslError, sizeof(sslError));
        if (code) Logger::error("TLS error " + String(code) + ": " + sslError);
    }
#endif
    return false;
}

void MQTTManager::handleConnection() {
    if (!mqttClient.connected() && wifiManager->isConnected() && wifiManager->getCurrentMode() == WIFI_CONN_CLIENT) {
        unsigned long now = millis();
        if (now - _lastReconnectAttempt >= MQTT_RECONNECT_INTERVAL) {
            _lastReconnectAttempt = now;
            Logger::info("Attempting MQTT reconnection...");
            connectToMQTT(mqttServer, mqttPort, mqttUser, mqttPassword, mqttTopic, sessionName);
        }
    }
    if (mqttClient.connected()) {
        mqttClient.loop();
    }
}

bool MQTTManager::publish(const String& subtopic, const String& payload, bool retained) {
    if (!mqttClient.connected()) {
        Logger::warning("Attempted MQTT publish while the client is not connected.");
        return false;
    }
    String fullTopic = topicBase + "/" + subtopic;
    bool ok = mqttClient.publish(fullTopic.c_str(), payload.c_str(), retained);
    if (!ok) Logger::error("MQTT publish failed on: " + fullTopic);
    return ok;
}

const char* MQTTManager::getCaPem() const {
    return mqttCa.isEmpty() ? MQTT_DEFAULT_ROOT_CA : mqttCa.c_str();
}

bool MQTTManager::waitForTimeSync(unsigned long timeoutMs) {
    if (!ntpStarted) {
        startTimeSync();
    }
    unsigned long start = millis();
    while (!isTimeSynced() && millis() - start < timeoutMs) {
        delay(200);
        yield();
    }
    return isTimeSynced();
}

void MQTTManager::disconnectForUpdate() {
    if (mqttClient.connected()) {
        mqttClient.disconnect();
    }
}

bool MQTTManager::isConnected() {
    return mqttClient.connected();
}

void MQTTManager::setCallback(MessageCallback cb) {
    messageCallback = cb;
}

// Static bridge -> instance: converts raw PubSubClient types to String
void MQTTManager::staticCallback(char* topic, uint8_t* payload, unsigned int length) {
    if (!_instance) return;
    Logger::debug("Message received on topic: " + String(topic));
    char json[length + 1];
    strncpy(json, (const char*)payload, length);
    json[length] = '\0';
    DynamicJsonDocument doc(MQTT_BUFFER_SIZE);
    DeserializationError error = deserializeJson(doc, json);
    if (error) {
        Logger::error("JSON deserialization error: " + String(error.c_str()));
        return;
    }
    if (_instance->messageCallback) {
        _instance->messageCallback(String(topic), doc);
    }
}

void MQTTManager::saveCredentials(const String& newServer, int newPort,
                                  const String& newUser, const String& newPassword,
                                  const String& newTopic, bool newTls, const String& newCaPem,
                                  const String& newNtpServer) {
    if (mqttClient.connected()) {
        mqttClient.disconnect();
    }
    mqttServer   = newServer;
    mqttPort     = newPort;
    mqttUser     = newUser;
    mqttPassword = newPassword;
    mqttTopic    = newTopic;
    mqttTls      = newTls;
    mqttCa       = newCaPem;
    mqttNtp      = newNtpServer;
    topicBase   = String(MQTT_BASE_TOPIC) + "/" + mqttTopic;
    applyTransport();
    mqttClient.setServer(mqttServer.c_str(), mqttPort);
    mqttClient.setCallback(staticCallback);
    StorageManager::saveMQTTConfig(mqttServer, mqttPort, mqttUser, mqttPassword, mqttTopic, mqttTls, mqttNtp);
    StorageManager::saveMQTTCa(mqttCa);
}

bool MQTTManager::loadCredentials() {
    bool ok = StorageManager::loadMQTTConfig(mqttServer, mqttPort, mqttUser, mqttPassword, mqttTopic, mqttTls, mqttNtp);
    if (ok) {
        StorageManager::loadMQTTCa(mqttCa);
    }
    return ok;
}