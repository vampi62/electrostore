#include <Arduino.h>
#include "config.h"
#include "WiFiManager.h"
#include "WebServer.h"
#include "StorageManager.h"
#include "MQTTManager.h"
#include "update/FirmwareUpdate.h"
#include "StripLedManager.h"
#include "Logger.h"

WiFiManager     wifiManager;
StripLedManager stripLedManager;
MQTTManager     mqttManager(&wifiManager);

// Firmware update: the manager first, then the methods wanted in this project (each one exists only if its files are
// in src/update/ and it is not switched off, see config.h).
UpdateManager       updater;
#if UPDATE_ENABLE_ARDUINO_OTA
UpdateArduinoOTA    updateOta(updater);       // PlatformIO / Arduino IDE upload, while the OTA window is open
#endif
#if UPDATE_ENABLE_HTTP_PULL
UpdateHttpPull      updatePull(updater);      // download commanded through MQTT
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
UpdateWebUpload     updateUpload(updater);    // .bin uploaded from the web interface
#endif

WebServer       webServer(&wifiManager, &mqttManager, &updater);

void setup() {
    Serial.begin(115200);
    delay(1000);

    Logger::info("Starting ESP...");

    // Initialize StripLed ws2812b module
    stripLedManager.begin();

    stripLedManager.setLed(0, 255, 255, 255, 1, 100); // LED 1 white

    // Initialize storage
    if (!StorageManager::begin()) {
        Logger::error("LittleFS initialization error");
        // LED 1 blinking red to signal the error
        while (true) {
            stripLedManager.setLed(0, 255, 0, 0, 1, 100); // LED 1 red blinking
            delay(250);
            stripLedManager.setLed(0, 0, 0, 0, 1, 100); // LED off
            delay(250);
        }
    }

    stripLedManager.setLed(0, 0, 0, 255, 1, 100); // LED 1 blue (initialization complete)

    // Before the WiFi connection, to get the NTP server offered by DHCP
    mqttManager.prepareTimeSource();

    // Initialize WiFi
    if (!wifiManager.begin()) {
        Logger::warning("Starting in AP mode");
        // LED 1 cyan blinking to signal AP mode
        stripLedManager.setLed(0, 0, 255, 255, 3, 100); // LED 1 cyan blinking
    } else {
        Logger::info("WiFi connection established");
        // LED 1 cyan to signal that the WiFi connection is OK
        stripLedManager.setLed(0, 0, 255, 255, 1, 100); // LED 1 cyan
    }

    // Initialize the firmware update methods
    // LED 1 is orange while an update is received, and goes off when it ends (success: the ESP restarts right after).
    // Events come from loop(), so this is safe even for an update received by the web server task.
    updater.onStateChange([](UpdateState state) {
        if (state == UpdateState::Receiving) {
            stripLedManager.setLed(0, 255, 100, 0, 1, 600000);
        } else {
            stripLedManager.setLed(0, 0, 0, 0, 0, 0);
        }
        stripLedManager.show();
    });
#if UPDATE_ENABLE_HTTP_PULL
    // The HTTPS download reuses the trust anchor and the NTP settings of the MQTT connection.
    updatePull.setCaProvider([]() { return mqttManager.getCaPem(); });
    updatePull.setClockWait([](unsigned long timeoutMs) { return mqttManager.waitForTimeSync(timeoutMs); });
  #if defined(ESP8266)
    // RAM is too tight for two TLS sessions: close the MQTT one during the download (loop() reconnects afterwards).
    updatePull.setBeforeDownload([]() { mqttManager.disconnectForUpdate(); });
  #endif
#endif
    updater.begin();

    // Initialize MQTT
    mqttManager.setCallback([](const String& topic, const DynamicJsonDocument& payload) {
#if UPDATE_ENABLE_HTTP_PULL
        // Firmware update command: electrostore/<topic>/update (executed from loop())
        if (topic.endsWith("/" UPDATE_MQTT_SUBTOPIC)) {
            updatePull.schedule(payload);
            return;
        }
#endif
        if (payload.containsKey("leds"))
        {
            JsonArrayConst ledsArray = payload["leds"].as<JsonArrayConst>();
            Logger::info("Received leds configuration via MQTT");
            Logger::info("Number of leds: " + String(ledsArray.size()));
            for (size_t i = 0; i < ledsArray.size(); i++)
            {
                int indextab = ledsArray[i]["index"];
                if (indextab >= LED_COUNT)
                {
                    continue;
                }
                if (HAS_LED_IN_BOX) {
                    // If a LED is in the box, shift the index to avoid overwriting LED 1
                    stripLedManager.leds[indextab + 1]->red = ledsArray[i]["red"];
                    stripLedManager.leds[indextab + 1]->green = ledsArray[i]["green"];
                    stripLedManager.leds[indextab + 1]->blue = ledsArray[i]["blue"];
                    stripLedManager.leds[indextab + 1]->module = ledsArray[i]["module"];
                    stripLedManager.leds[indextab + 1]->delayTime = ledsArray[i]["delay"];
                }
                else
                {
                    stripLedManager.leds[indextab]->red = ledsArray[i]["red"];
                    stripLedManager.leds[indextab]->green = ledsArray[i]["green"];
                    stripLedManager.leds[indextab]->blue = ledsArray[i]["blue"];
                    stripLedManager.leds[indextab]->module = ledsArray[i]["module"];
                    stripLedManager.leds[indextab]->delayTime = ledsArray[i]["delay"];
                }
            }
        }
    });
    if (!mqttManager.begin()) {
        Logger::warning("MQTT initialization failed");
        if (wifiManager.getCurrentMode() == WIFI_CONN_CLIENT) {
            // Connected as WiFi client but MQTT connection error, LED 1 purple to signal the error
            stripLedManager.setLed(0, 255, 0, 255, 3, 10000); // LED 1 purple blinking
        }
    } else {
        Logger::info("MQTT initialized successfully");
        // LED 1 green to signal that the MQTT connection is OK
        stripLedManager.setLed(0, 0, 255, 0, 1, 10000); // LED 1 green
    }

    // Start web server (the update methods that have a web part must be attached before)
#if UPDATE_ENABLE_ARDUINO_OTA
    webServer.attachUpdate(&updateOta);
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
    webServer.attachUpdate(&updateUpload);
#endif
    webServer.begin();

    Logger::info("Setup complete");
}

void loop() {
    wifiManager.handleConnection();
    mqttManager.handleConnection();
    updater.handle();
    static unsigned long lastShow = 0;
    if (millis() - lastShow >= 20) {  // ~50 fps
        lastShow = millis();
        stripLedManager.show();
    }
}