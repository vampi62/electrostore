#ifndef UPDATE_HTTP_PULL_H
#define UPDATE_HTTP_PULL_H

#include "UpdateConfig.h"

#if UPDATE_ENABLE_HTTP_PULL

#include <Arduino.h>
#include <ArduinoJson.h>
#include <functional>
#include "UpdateManager.h"

// Firmware downloaded from an HTTP(S) URL given by a command. The command is delivered by the application, for
// instance from an MQTT message: this class does not know where it comes from.
//
// Command: {"version":"1.3.0","sha256":"<64 hex>","size":123456,"url":"https://host/path?code=..."}
//
// schedule() only validates and stores the command (it can be called from a network callback): the download itself is
// blocking and runs from loop() (handle). The binary is streamed to the flash while its SHA-256 is computed; it is
// only committed when size and hash match the ones announced in the command, otherwise the running firmware is left
// untouched.
class UpdateHttpPull : public UpdateMethod {
public:
    // PEM of the CA that signs the download server. Without it, https:// urls are refused.
    using CaProvider = std::function<const char*()>;
    // Blocks until the clock is valid (needed to check the certificate dates) or the timeout expires. Optional: by
    // default it only waits for time() to become valid, so the application must have started SNTP.
    using ClockWait  = std::function<bool(unsigned long timeoutMs)>;
    using Hook       = std::function<void()>;

    explicit UpdateHttpPull(UpdateManager& manager) : UpdateMethod(manager) {}

    const char* name() const override { return "http-pull"; }
    void handle() override;

    void setCaProvider(CaProvider cb)     { _caProvider = cb; }
    void setClockWait(ClockWait cb)       { _clockWait = cb; }
    // Called right before the download, e.g. to free the RAM held by an MQTT TLS session.
    void setBeforeDownload(Hook cb)       { _beforeDownload = cb; }

    // Validates a command. Returns false (and logs why) if it is rejected.
    bool schedule(const JsonDocument& command);

    bool   isPending()    const { return _pending; }
    String getLastError() const { return _lastError; }

private:
    CaProvider _caProvider;
    ClockWait  _clockWait;
    Hook       _beforeDownload;

    bool     _pending = false;
    String   _version;
    String   _sha256;
    String   _url;
    uint32_t _size = 0;
    String   _lastError;

    bool download();
    bool waitForClock();
    bool reject(const String& reason);   // command refused: logs it
    bool fail(const String& reason);     // download failed: only remembers it
};

#endif // UPDATE_ENABLE_HTTP_PULL
#endif
