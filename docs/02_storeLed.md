# Hardware Modules Documentation

This guide covers the setup and programming of the ESP-based hardware modules used in ElectroStore.

## LedStorage Module

### Required Materials

| Quantity | Component |
|----------|-----------|
| 1 | ESP-01 (ESP8266) or ESP32 |
| X | WS2812B LED strip |
| 1 | WS2812 LED controller for ESP01 |
| 1 | Micro-USB connector |
| 1 | 3D printed case |
| 1 | 3D printed LED mounting support |

### Wiring Diagram

![Wiring Diagram](assets/espLedStoreWire.PNG)

### 3D Printing

The 3D files are located in the `ledstore/3d/` folder. Print the case and LED mounting supports to securely install the module on your storage units.

Compatible with Parkside drawer cabinets from Lidl:  
https://www.lidl.fr/p/parkside-casiers-a-tiroirs/p100377898

### Initial Setup with PlatformIO

#### Prerequisites

1. Install [VS Code](https://code.visualstudio.com/)
2. Install the [PlatformIO IDE extension](https://platformio.org/install/ide?install=vscode)
3. Clone or download the ElectroStore repository

#### First USB Upload

1. Open VS Code and navigate to the project folder:
   ```
   ledstore/ledstore_esp_arduino/
   ```

2. Open the PlatformIO sidebar (click the alien icon on the left)

3. Connect your ESP module to your computer via USB

4. Edit `platformio.ini` and update the `upload_port` in the `[env]` section:
   ```ini
   [env]
   upload_speed = 115200
   upload_port = COM6  ; Windows: COMx, Linux/macOS: /dev/ttyUSBx
   ```

5. Select the correct environment:
   - For ESP8266: `env:esp8266`
   - For ESP32: `env:esp32`

6. Click on "Upload" in the PlatformIO sidebar under your selected environment

7. Wait for the upload to complete. The ESP will restart automatically.

#### First Configuration

1. After the first upload, the ESP will create its own WiFi network:
   - **SSID**: `ESP_Config`
   - **Password**: `ConfigPass`

2. Connect to this network with your computer or smartphone

3. Open a web browser and navigate to: `http://192.168.4.1`

4. Configure the following settings:
   - **WiFi Settings**: Enter your WiFi SSID and password
   - **MQTT Settings**: Enter your MQTT broker address, port, username, and password. The username must be the store's **MQTT name** (the broker only lets a store read/write its own topics). Tick **Use TLS** only if the broker is reached through a reverse proxy that terminates TLS (see below)
   - **User Settings**: Set a password to protect access to configuration pages
   - **Firmware Update**: Update the firmware from the browser (upload a `.bin` file), or open the OTA window to update it from PlatformIO

5. Save the configuration. The ESP will restart and connect to your WiFi network.

#### OTA Updates with PlatformIO

After opening the OTA window in the **Firmware Update** page of the web interface (it stays open 5 minutes), you can update the firmware wirelessly without USB connection.

1. Find your ESP's IP address (check your router's DHCP table or the web interface)

2. Create an OTA environment in `platformio.ini`:
   ```ini
   ; ─── ESP8266 OTA ──────────────────────────────────────────────────────────
   [env:esp8266_ota]
   extends = env:esp8266
   upload_protocol = espota
   upload_port = 192.168.1.100  ; Replace with your ESP's IP address
   upload_flags =
       --port=8100
       --auth=your_password  ; Password configured in User Settings, or "0" if none
   ```

   Or for ESP32:
   ```ini
   ; ─── ESP32 OTA ────────────────────────────────────────────────────────────
   [env:esp32_ota]
   extends = env:esp32
   upload_protocol = espota
   upload_port = 192.168.1.100  ; Replace with your ESP's IP address
   upload_flags =
       --port=8100
       --auth=your_password  ; Password configured in User Settings, or "0" if none
   ```

3. In PlatformIO sidebar, select the OTA environment (`esp8266_ota` or `esp32_ota`)

4. Click "Upload" to flash the firmware over WiFi

**Note**: The ESP must be powered on and connected to the same network as your computer for OTA updates to work.

#### Uploading a firmware file from the web interface

The **Firmware Update** page of the ledstore (`http://<ip>/update`) has an *Upload a firmware file* form: pick the `firmware.bin` built for your board (or the `ledstore-<board>-<version>.bin` attached to a [GitHub release](https://github.com/vampi62/electrostore/releases)) and click *Upload & Install*. The file is written to the flash while it is received, then the ESP restarts on the new firmware. The page asks for the web interface credentials when some are set.

The same endpoint can be used from a shell: `curl -u user:password -F "firmware=@firmware.bin" http://<ip>/update`.

On an ESP8266 with a 1 MB flash, use `firmware.bin.gz` (or `ledstore-esp8266-<version>.bin.gz`) instead: see below.

Requirements and limits:

- Only one update runs at a time (browser upload, OTA window and remote update share the flash): a second one is refused until the first ends.
- The file must be a `.bin` (or `.bin.gz` on ESP8266) built for the same board family; a file that is not a valid ESP image, or too big for the free flash, is rejected and the running firmware is left untouched.
- Like the other pages, the form is not protected in AP mode (authentication is disabled there to allow a reset).

#### Remote updates from the web interface (no PlatformIO needed)

A store running a firmware that supports it can be updated from ElectroStore itself:

1. **Add the firmware to the server.** Download the `ledstore-<board>-<version>.bin` files attached to the [GitHub release](https://github.com/vampi62/electrostore/releases) and upload them in the **Ledstore firmwares** page (admin only), choosing the board (`esp32` / `esp8266`) that matches the file. The server computes the SHA-256 of the file; you can also paste the one you expect and the upload is refused if it differs.
2. **Update a store.** Open the store page, pick a version in **Firmware update** and click *Install* (or call `POST /api/store/{id}/update` with `{"version": "1.3.0"}`). The store must be online and must have reported its board.
3. The API publishes the command on `electrostore/<mqtt name>/update`; the store downloads the binary from the one-time URL contained in it (valid for 10 minutes by default, `Ledstore:OtaWindowSeconds`), verifies its SHA-256, flashes it and restarts. Its new version then appears on the store page.

Requirements and limits:

- The version shown on the store page comes from the store's own `online` message: a store running an older firmware reports no version/board and must be flashed once with PlatformIO (USB or ArduinoOTA) before it can be updated remotely.
- The broker ACL must let the stores read `electrostore/%u/update` and the API write `electrostore/+/update` (see [installation](01_installation.md); an existing `mosquitto.acl` must be completed).
- The download URL is built from `Ledstore:PublicApiUrl` (or the URL of the request). With an `https://` URL the ledstore validates the certificate with the CA of its MQTT settings (the built-in Let's Encrypt root by default) and needs NTP time; an `http://` URL works on a trusted network. Behind a reverse proxy, set `Ledstore:PublicApiUrl`: the URL of the request is then usually the internal `http://` one. Over HTTPS an ESP8266 downloads the file in small pieces (`Range` requests) to fit in its RAM, so the proxy must let the `Range` header through.
- The firmware version is injected at build time from the git tag (`vX.Y.Z` → `X.Y.Z`; `dev-<sha>` for other builds, `dev` for a local build), there is nothing to edit in `config.h`.
- The new firmware is stored next to the running one before replacing it. On an ESP8266 with a 1 MB flash (`1M64` layout) it only fits compressed: add the `.bin.gz` to the server (the `.bin` is refused by the store for lack of space). `esp8266_ota` sends the compressed file by itself, and the build prints the remaining OTA margin. A store whose current firmware is too big for this must be flashed once by USB.
- A binary is only accepted by the server if it starts with the ESP image magic byte (`0xE9`), or is a gzip file for `esp8266`, and is at most `FileValidation:MaxFirmwareSizeMB` (4 MB).

### Status LED

The first LED on the WS2812B strip indicates the module status:

| Color | Status |
|-------|--------|
| White | Initialization |
| Red blinking | File system error |
| Blue | Initialization complete |
| Cyan blinking | WiFi not found switch to AP mode |
| Cyan | WiFi connected successfully |
| Purple blinking | MQTT connection failed |
| Green | MQTT connected successfully |
| Orange | Receiving / installing a firmware update (remote, browser upload or OTA) |

---

## Troubleshooting

### Upload fails with "espcomm_sync failed"

- Check that the correct COM port is selected
- For ESP32-CAM, ensure GPIO0 is connected to GND during upload
- Try reducing upload speed to 115200 or 9600

### OTA update fails

- Verify the ESP is connected to WiFi (check status LED)
- Ensure the IP address in `upload_port` is correct
- Check that the password in `upload_flags --auth` matches the configured password
- Make sure your computer and ESP are on the same network

### ESP creates its own WiFi network after configuration

- WiFi credentials may be incorrect
- Check WiFi signal strength at the ESP location
- Verify the WiFi network is 2.4GHz (ESP modules don't support 5GHz)

### Status LED shows purple (MQTT connection failed)

- Verify MQTT broker is running and accessible
- Check MQTT credentials (username/password)
- Ensure MQTT port is correct (default: 1883, or 8883 with TLS)
- Check firewall rules allow MQTT connections
- With TLS: see [MQTT over TLS](#mqtt-over-tls)

### MQTT over TLS

TLS is **optional** (checkbox *Use TLS* in *MQTT Settings*). Use it when the ESP reaches the broker outside your local network, typically through Traefik (see [Installation](01_installation.md#mqtt-broker-mosquitto)).

- The ESP verifies the broker certificate. By default it trusts the **Let's Encrypt root (ISRG Root X1)** built into the firmware, which is what Traefik uses with a Let's Encrypt cert resolver: **no certificate has to be uploaded**.
- For another CA (internal CA, self-signed broker, ZeroSSL...), paste the CA certificate (PEM) in the *Custom CA certificate* field.
- Use a **hostname** matching the certificate (not an IP address).
- The ESP needs an NTP server to set its clock, which is required to check the certificate validity dates. Until the clock is synchronised the connection is retried every few seconds. The server is chosen in this order:
  1. the **NTP server** field of *MQTT Settings* (hostname or IP address), used alone,
  2. else the one offered by your **DHCP** server (option 42), with the public servers below as fallback. It is read when the ESP obtains its address: restart the ESP after changing this option on your router, or after emptying the NTP server field,
  3. else `pool.ntp.org` and `time.google.com` (requires Internet access).
- ESP32 is the reference board. On ESP8266, TLS uses BearSSL with reduced buffers and RAM is tight: prefer an ESP32 for TLS.
- Files saved by an older firmware have no TLS setting: the connection stays in plain text until you enable it.