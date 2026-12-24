#include "UpdateHttpPull.h"

#if UPDATE_ENABLE_HTTP_PULL

#include <memory>
#include <time.h>

#if defined(ESP32)
  #include <HTTPClient.h>
  #include <WiFiClientSecure.h>
  #include <mbedtls/version.h>
  #include <mbedtls/sha256.h>
#elif defined(ESP8266)
  #include <ESP8266HTTPClient.h>
  #include <WiFiClientSecureBearSSL.h>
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

} // namespace

// A command that cannot even be accepted: nothing was claimed, so the state of the manager is left alone.
bool UpdateHttpPull::reject(const String& reason) {
    _lastError = reason;
    UPDATE_LOG_ERROR("Firmware update (http-pull): " + reason);
    return false;
}

// The download failed: handle() hands the reason to the manager, which logs it.
bool UpdateHttpPull::fail(const String& reason) {
    _lastError = reason;
    return false;
}

bool UpdateHttpPull::schedule(const JsonDocument& command) {
    if (_pending || core.busy()) {
        return reject("an update is already in progress, command ignored");
    }
    String newVersion = command["version"] | "";
    String newSha     = command["sha256"]  | "";
    String newUrl     = command["url"]     | "";
    uint32_t newSize  = command["size"]    | 0UL;

    if (!isValidVersion(newVersion))   return reject("invalid version in command");
    if (!isHex64(newSha))              return reject("invalid sha256 in command");
    if (newSize == 0)                  return reject("missing size in command");
    if (newUrl.length() == 0 || newUrl.length() > UPDATE_PULL_MAX_URL_LENGTH ||
        !(newUrl.startsWith("http://") || newUrl.startsWith("https://"))) {
        return reject("invalid url in command");
    }
    newSha.toLowerCase();

    _version = newVersion;
    _sha256  = newSha;
    _url     = newUrl;
    _size    = newSize;
    _pending = true;
    _lastError = "";
    // the url carries a one-time secret: it is deliberately not logged
    UPDATE_LOG_INFO("Firmware update to version " + _version + " scheduled (" + String(_size) + " bytes)");
    return true;
}

void UpdateHttpPull::handle() {
    if (!_pending) return;
    _pending = false;

    if (!core.tryAcquire(name())) {
        reject("another update is in progress, command dropped");
        return;
    }
    // The download blocks loop(): let the application show it (status LED...) before it starts.
    core.flushEvents();

    if (download()) {
        core.release(true);
        core.scheduleRestart(500);
    } else {
        core.release(false, _lastError);
    }
}

bool UpdateHttpPull::waitForClock() {
    if (_clockWait) return _clockWait(UPDATE_PULL_CLOCK_TIMEOUT_MS);
    unsigned long start = millis();
    while (time(nullptr) < (time_t)UPDATE_MIN_VALID_EPOCH && millis() - start < UPDATE_PULL_CLOCK_TIMEOUT_MS) {
        delay(200);
        yield();
    }
    return time(nullptr) >= (time_t)UPDATE_MIN_VALID_EPOCH;
}

bool UpdateHttpPull::download() {
    const bool https = _url.startsWith("https://");

    if (_beforeDownload) _beforeDownload();

    std::unique_ptr<WiFiClient> client;
#if defined(ESP8266)
    std::unique_ptr<BearSSL::X509List> trustAnchors;
#endif
    if (https) {
        const char* ca = _caProvider ? _caProvider() : nullptr;
        // the PEM may be in flash (PROGMEM), where the ESP8266 cannot read a single byte directly
        if (!ca || !pgm_read_byte(ca)) {
            return fail("https url but no CA certificate to validate it");
        }
        // Certificate validity dates cannot be checked without a clock.
        if (!waitForClock()) {
            return fail("time not synchronised, cannot validate the HTTPS certificate");
        }
#if defined(ESP32)
        auto* secure = new WiFiClientSecure();
        secure->setCACert(ca);
        client.reset(secure);
#else
        auto* secure = new BearSSL::WiFiClientSecure();
        trustAnchors.reset(new BearSSL::X509List(ca));
        secure->setTrustAnchors(trustAnchors.get());
        secure->setX509Time(time(nullptr));
        secure->setBufferSizes(UPDATE_PULL_TLS_RX_BUFFER, UPDATE_PULL_TLS_TX_BUFFER);
        client.reset(secure);
#endif
    } else {
        client.reset(new WiFiClient());
    }

    HTTPClient http;
    http.setTimeout(UPDATE_PULL_TIMEOUT_MS);
    if (!http.begin(*client, _url)) {
        return fail("cannot open the download url");
    }

    // Over https the file can be asked in small ranges on the same connection: no TLS record is then bigger than a
    // small RX buffer. 0 = in one request.
    const uint32_t chunkSize = https ? UPDATE_PULL_CHUNK_SIZE : 0;
    const bool ranged = chunkSize > 0 && chunkSize < _size;

    Sha256 hash;
    uint8_t buffer[1024];
    uint32_t written = 0;
    uint8_t lastByte = 0;
    bool flashing = false;

    // Once flashing has started, a failure must also drop the partial image.
    auto abortDownload = [&](const String& reason) {
        if (flashing) core.abortFlash();
        http.end();
        return fail(reason);
    };

    while (written < _size) {
        const uint32_t expected = ranged ? min(chunkSize, _size - written) : _size;
        if (ranged) {
            // request headers are cleared by each response
            http.addHeader("Range", "bytes=" + String(written) + "-" + String(written + expected - 1));
        }

        int code = http.GET();
        if (ranged && code == HTTP_CODE_OK) {
            return abortDownload("the server ignored the Range header (HTTP 200)");
        }
        if (code != (ranged ? HTTP_CODE_PARTIAL_CONTENT : HTTP_CODE_OK)) {
            return abortDownload("download refused, HTTP status " + String(code));
        }

        // A range must announce its exact length, so that nothing is left to read before the next request.
        int contentLength = http.getSize();
        if ((ranged || contentLength > 0) && (uint32_t)contentLength != expected) {
            return abortDownload("size mismatch: expected " + String(expected) + ", server sends " + String(contentLength));
        }

        if (!flashing) {
            if (!core.beginFlash(_size)) {
                return abortDownload("not enough space for the update (" + core.flashError() + ")");
            }
            flashing = true;
        }

        WiFiClient* stream = http.getStreamPtr();
        if (!stream) {
            return abortDownload("connection lost");
        }
        const uint32_t end = written + expected;
        unsigned long lastData = millis();

        while (written < end) {
            size_t available = stream->available();
            if (available > 0) {
                size_t toRead = min(min(available, sizeof(buffer)), (size_t)(end - written));
                int n = stream->readBytes(buffer, toRead);
                if (n <= 0) continue;
                hash.update(buffer, n);
                size_t toWrite = n;
                if (written + n == _size) {
                    // Last chunk: keep its final byte back. Until it is written the image is incomplete, which is what
                    // makes abortFlash() safe on the ESP8266 (its Updater would commit a complete image).
                    lastByte = buffer[n - 1];
                    toWrite = n - 1;
                }
                if (toWrite > 0 && !core.writeFlash(buffer, toWrite)) {
                    return abortDownload("flash write error");
                }
                written += n;
                core.setProgress((uint8_t)((uint64_t)written * 100 / _size));
                lastData = millis();
            } else {
                if (!stream->connected()) break;
                if (millis() - lastData > UPDATE_PULL_TIMEOUT_MS) {
                    return abortDownload("download timeout");
                }
                delay(1);
            }
            yield();
        }
        if (written != end) {
            return abortDownload("incomplete download: " + String(written) + "/" + String(_size) + " bytes");
        }
    }
    http.end();

    // Checked BEFORE the image is completed: it is only committed once it matches the announced hash.
    String computed = hash.hex();
    if (computed != _sha256) {
        core.abortFlash();
        return fail("sha256 mismatch, update rejected");
    }
    if (!core.writeFlash(&lastByte, 1)) {
        core.abortFlash();
        return fail("flash write error (last byte)");
    }

    if (!core.endFlash()) {
        return fail("could not finalize the update (" + core.flashError() + ")");
    }
    return true;
}

#endif // UPDATE_ENABLE_HTTP_PULL
