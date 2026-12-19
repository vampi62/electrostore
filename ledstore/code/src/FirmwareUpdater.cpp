#include "FirmwareUpdater.h"
#include "MQTTManager.h"
#include "config.h"
#include "Logger.h"
#include <memory>
#include <time.h>

#if defined(ESP32)
  #include <HTTPClient.h>
  #include <WiFiClientSecure.h>
  #include <Update.h>
  #include <mbedtls/version.h>
  #include <mbedtls/sha256.h>
#elif defined(ESP8266)
  #include <ESP8266HTTPClient.h>
  #include <WiFiClientSecureBearSSL.h>
  #include <Updater.h>
  #include <bearssl/bearssl_hash.h>
#else
  #error "board not supported"
#endif

namespace {

// Incremental SHA-256, same interface on both platforms.
class Sha256 {
public:
    Sha256() {
#if defined(ESP32)
        mbedtls_sha256_init(&ctx);
  #if MBEDTLS_VERSION_MAJOR >= 3
        mbedtls_sha256_starts(&ctx, 0);
  #else
        mbedtls_sha256_starts_ret(&ctx, 0);
  #endif
#else
        br_sha256_init(&ctx);
#endif
    }
    ~Sha256() {
#if defined(ESP32)
        mbedtls_sha256_free(&ctx);
#endif
    }
    void update(const uint8_t* data, size_t len) {
#if defined(ESP32)
  #if MBEDTLS_VERSION_MAJOR >= 3
        mbedtls_sha256_update(&ctx, data, len);
  #else
        mbedtls_sha256_update_ret(&ctx, data, len);
  #endif
#else
        br_sha256_update(&ctx, data, len);
#endif
    }
    String hex() {
        uint8_t digest[32];
#if defined(ESP32)
  #if MBEDTLS_VERSION_MAJOR >= 3
        mbedtls_sha256_finish(&ctx, digest);
  #else
        mbedtls_sha256_finish_ret(&ctx, digest);
  #endif
#else
        br_sha256_out(&ctx, digest);
#endif
        String out;
        out.reserve(64);
        for (uint8_t i = 0; i < 32; i++) {
            char b[3];
            snprintf(b, sizeof(b), "%02x", digest[i]);
            out += b;
        }
        return out;
    }
private:
#if defined(ESP32)
    mbedtls_sha256_context ctx;
#else
    br_sha256_context ctx;
#endif
};

bool isHex64(const String& s) {
    if (s.length() != 64) return false;
    for (size_t i = 0; i < s.length(); i++) {
        if (!isxdigit((unsigned char)s[i])) return false;
    }
    return true;
}

// Same charset as the version registered in the API and injected by the CI workflow.
bool isValidVersion(const String& v) {
    if (v.length() == 0 || v.length() > 32) return false;
    for (size_t i = 0; i < v.length(); i++) {
        char c = v[i];
        if (!(isalnum((unsigned char)c) || c == '.' || c == '_' || c == '-')) return false;
    }
    return true;
}

// Cancels the running update WITHOUT committing it.
// The ESP8266 Updater has no abort(): there, end(false) fails and resets the updater as long as the image is incomplete,
// which download() guarantees by withholding the last byte until the SHA-256 has been verified.
void abortUpdate() {
#if defined(ESP32)
    Update.abort();
#else
    Update.end(false);
#endif
}

} // namespace

FirmwareUpdater::FirmwareUpdater(MQTTManager* mqtt) : mqttManager(mqtt) {}

bool FirmwareUpdater::fail(const String& reason) {
    lastError = reason;
    Logger::error("Firmware update: " + reason);
    return false;
}

bool FirmwareUpdater::schedule(const JsonDocument& payload) {
    if (pending || running) {
        return fail("an update is already in progress, command ignored");
    }
    String newVersion = payload["version"] | "";
    String newSha     = payload["sha256"]  | "";
    String newUrl     = payload["url"]     | "";
    uint32_t newSize  = payload["size"]    | 0UL;

    if (!isValidVersion(newVersion))   return fail("invalid version in command");
    if (!isHex64(newSha))              return fail("invalid sha256 in command");
    if (newSize == 0)                  return fail("missing size in command");
    if (newUrl.length() == 0 || newUrl.length() > OTA_MAX_URL_LENGTH ||
        !(newUrl.startsWith("http://") || newUrl.startsWith("https://"))) {
        return fail("invalid url in command");
    }
    newSha.toLowerCase();

    version = newVersion;
    sha256  = newSha;
    url     = newUrl;
    size    = newSize;
    pending = true;
    lastError = "";
    // the url carries a one-time secret: it is deliberately not logged
    Logger::info("Firmware update to version " + version + " scheduled (" + String(size) + " bytes)");
    return true;
}

void FirmwareUpdater::handle() {
    if (!pending || running) return;
    pending = false;
    running = true;

    if (startCallback) startCallback();

    if (download()) {
        Logger::info("Firmware update to " + version + " installed, restarting...");
        delay(500);
        ESP.restart();
    }
    running = false;
}

bool FirmwareUpdater::download() {
    const bool https = url.startsWith("https://");

#if defined(ESP8266)
    // Free the BearSSL buffers held by the MQTT TLS connection: RAM is too tight for two TLS sessions.
    mqttManager->disconnectForUpdate();
#endif

    std::unique_ptr<WiFiClient> client;
#if defined(ESP8266)
    std::unique_ptr<BearSSL::X509List> trustAnchors;
#endif
    if (https) {
        // Certificate validity dates cannot be checked without a clock.
        if (!mqttManager->waitForTimeSync(15000)) {
            return fail("NTP time not synchronised, cannot validate the HTTPS certificate");
        }
#if defined(ESP32)
        auto* secure = new WiFiClientSecure();
        secure->setCACert(mqttManager->getCaPem());
        client.reset(secure);
#else
        auto* secure = new BearSSL::WiFiClientSecure();
        trustAnchors.reset(new BearSSL::X509List(mqttManager->getCaPem()));
        secure->setTrustAnchors(trustAnchors.get());
        secure->setX509Time(time(nullptr));
        secure->setBufferSizes(MQTT_TLS_RX_BUFFER, MQTT_TLS_TX_BUFFER);
        client.reset(secure);
#endif
    } else {
        client.reset(new WiFiClient());
    }

    HTTPClient http;
    http.setTimeout(OTA_HTTP_TIMEOUT_MS);
    if (!http.begin(*client, url)) {
        return fail("cannot open the download url");
    }

    int code = http.GET();
    if (code != HTTP_CODE_OK) {
        http.end();
        return fail("download refused, HTTP status " + String(code));
    }

    int contentLength = http.getSize();
    if (contentLength > 0 && (uint32_t)contentLength != size) {
        http.end();
        return fail("size mismatch: command announces " + String(size) + ", server sends " + String(contentLength));
    }

#if defined(ESP32)
    if (!Update.begin(size, U_FLASH)) {
#else
    if (!Update.begin(size)) {
#endif
        http.end();
        return fail("not enough space for the update (Update.begin failed)");
    }

    Sha256 hash;
    WiFiClient* stream = http.getStreamPtr();
    uint8_t buffer[1024];
    uint32_t written = 0;
    uint8_t lastByte = 0;
    unsigned long lastData = millis();

    while (written < size) {
        size_t available = stream->available();
        if (available > 0) {
            size_t toRead = min(min(available, sizeof(buffer)), (size_t)(size - written));
            int n = stream->readBytes(buffer, toRead);
            if (n <= 0) continue;
            hash.update(buffer, n);
            size_t toWrite = n;
            if (written + n == size) {
                // Last chunk: keep its final byte back, see abortUpdate().
                lastByte = buffer[n - 1];
                toWrite = n - 1;
            }
            if (toWrite > 0 && Update.write(buffer, toWrite) != toWrite) {
                abortUpdate();
                http.end();
                return fail("flash write error");
            }
            written += n;
            lastData = millis();
        } else {
            if (!stream->connected()) break;
            if (millis() - lastData > OTA_HTTP_TIMEOUT_MS) {
                abortUpdate();
                http.end();
                return fail("download timeout");
            }
            delay(1);
        }
        yield();
    }
    http.end();

    if (written != size) {
        abortUpdate();
        return fail("incomplete download: " + String(written) + "/" + String(size) + " bytes");
    }

    // Checked BEFORE the image is completed: it is only committed once it matches the announced hash.
    String computed = hash.hex();
    if (computed != sha256) {
        abortUpdate();
        return fail("sha256 mismatch, update rejected");
    }
    if (Update.write(&lastByte, 1) != 1) {
        abortUpdate();
        return fail("flash write error (last byte)");
    }

    if (!Update.end(true) || !Update.isFinished()) {
        return fail("Update.end failed, error " + String(Update.getError()));
    }
    return true;
}
