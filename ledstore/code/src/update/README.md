# Firmware update module

Self-contained: this folder can be copied into another ESP32 / ESP8266 (Arduino framework) project. Each way of
updating the firmware is one **method**, in its own pair of files, and only the methods you keep are compiled.

| Method | Files | What it does | Needs |
|---|---|---|---|
| core (always) | `UpdateManager.h/.cpp`, `UpdateConfig.h`, `FirmwareUpdate.h` | one update at a time, shared status, flash writer, deferred restart | nothing |
| `ARDUINO_OTA` | `UpdateArduinoOTA.h/.cpp` | push from PlatformIO / Arduino IDE (`upload_protocol = espota`), only while an *OTA window* is open | ArduinoOTA (built in) |
| `HTTP_PULL` | `UpdateHttpPull.h/.cpp` | downloads the firmware from an HTTP(S) URL given by a command, checks size and SHA-256 **before** committing | ArduinoJson; a CA + a clock for `https://` |
| `WEB_UPLOAD` | `UpdateWebUpload.h/.cpp` | `POST /update` endpoint: a `.bin` uploaded from a browser or `curl` | ESPAsyncWebServer |

## Choosing the methods

A method is on when its files are present, and off otherwise. Two ways to turn one off:

- delete its two files (`UpdateXxx.h` and `UpdateXxx.cpp`): nothing else to edit, the module detects it;
- or keep the files and set the flag to `0`, in `config.h` or per environment in `platformio.ini`:

  ```ini
  [env:esp8266]
  build_flags = -DUPDATE_ENABLE_WEB_UPLOAD=0 -DUPDATE_ENABLE_HTTP_PULL=0
  ```

  Flags: `UPDATE_ENABLE_ARDUINO_OTA`, `UPDATE_ENABLE_HTTP_PULL`, `UPDATE_ENABLE_WEB_UPLOAD`.

A disabled method compiles to an empty file: it costs no flash and pulls no library. The other options (hostname, port,
timeouts, ...) and their defaults are listed in `UpdateConfig.h`; override any of them in the project's `config.h`.

## Using it in a project

```cpp
#include "update/FirmwareUpdate.h"            // core + the enabled methods

UpdateManager    updater;                     // the manager first...
#if UPDATE_ENABLE_ARDUINO_OTA
UpdateArduinoOTA updateOta(updater);          // ...then the methods: they register themselves in it
#endif
#if UPDATE_ENABLE_HTTP_PULL
UpdateHttpPull   updatePull(updater);
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
UpdateWebUpload  updateUpload(updater);
#endif

void setup() {
    // optional: react to the start / end of an update (status LED...). Always called from loop().
    updater.onStateChange([](UpdateState state) { /* Receiving, Success, Failed */ });
    updater.begin();                          // after the WiFi is up
}

void loop() {
    updater.handle();
}
```

What each method needs from the project:

- **ARDUINO_OTA**: the application decides when to accept an upload: `updateOta.openWindow()` (for instance from a web
  page button). `setPassword()` changes the ArduinoOTA password.
- **HTTP_PULL**: the application passes it the command, from wherever it comes (MQTT, a web route...):
  `updatePull.schedule(jsonCommand)` with `{"version","sha256","size","url"}`. For an `https://` URL it must also give
  `setCaProvider()` (PEM of the CA of the server) and, if SNTP is not already running, `setClockWait()`. `http://` needs
  nothing. `setBeforeDownload()` runs just before the download to free RAM (e.g. close an MQTT TLS session).
  On an ESP8266, a whole file over `https://` needs a 16 KB `UPDATE_PULL_TLS_RX_BUFFER`. When the RAM does not allow
  it, set `UPDATE_PULL_CHUNK_SIZE` (e.g. 3072) with a smaller buffer: the file is then asked in `Range` requests on one
  connection, which the server must support.
- **WEB_UPLOAD**: `updateUpload.attach(server, isAuthorized)` on the `AsyncWebServer`, **before** `server.begin()`.
  `isAuthorized` must answer without sending a response (`request->authenticate()`). The page with the upload form
  belongs to the project: any `<form>` / `XMLHttpRequest` posting a `multipart/form-data` with a `.bin` file works.
  From a shell: `curl -u user:pass -F "firmware=@firmware.bin" http://<ip>/update`.

Anything reading the state (web page, JSON, display) uses the manager: `state()`, `busy()`, `method()`, `progress()`,
`lastError()`.

## Writing another method

Derive from `UpdateMethod`, give it a `name()`, and follow the sequence of `UpdateManager`:

```
tryAcquire(name())  ->  beginFlash(size)  ->  writeFlash(...) + setProgress()  ->  endFlash()
                    ->  release(true)  ->  scheduleRestart(ms)
on any failure:         abortFlash()  ->  release(false, reason)
```

`tryAcquire()` is what keeps two methods from writing the flash at the same time (the web upload runs in the network
task, the others in `loop()`).

## Good to know

- Declare the manager before the methods, in the same file (they register themselves in their constructor).
- Don't name a file of the project `Update.h`, `Updater.h` or `ArduinoOTA.h`: it would hide the framework's.
- `UpdateConfig.h` reads the project's `config.h` and `Logger.h` when they exist, so the module also builds in a
  project that has neither (it then logs on `Serial`).
- ESP8266: the new image is written at the end of the free flash, next to the running one. On a 1 MB board it only
  fits compressed: send `firmware.bin.gz` (every method accepts it, the bootloader decompresses it) and keep the
  firmware small. See `esp8266_ota_gzip.py` in this project.
