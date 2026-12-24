#include "WebServer.h"
#include "Logger.h"
#include "config.h"
#include "StorageManager.h"

WebServer::WebServer(WiFiManager* wm, MQTTManager* mm, UpdateManager* um) : wifiManager(wm), mqttManager(mm), updater(um) {
    server = new AsyncWebServer(WEB_SERVER_PORT);
}

WebServer::~WebServer() {
    server->end();
}

void WebServer::begin() {
    StorageManager::loadAuth(espUser, espPassword);
#if UPDATE_ENABLE_ARDUINO_OTA
    if (updateOta && wifiManager->isConnected() && wifiManager->getCurrentMode() == WIFI_CONN_CLIENT && espPassword.length() > 0) {
        updateOta->setPassword(espPassword);
    }
#endif
    setupRoutes();
    server->begin();
}

bool WebServer::isAuthorized(AsyncWebServerRequest *request) {
    // In AP mode, authentication is disabled to allow reset
    if (!wifiManager) return true;
    if (wifiManager->getCurrentMode() == WIFI_CONN_AP) {
        return true;
    }
    if (espUser.length() == 0 || espPassword.length() == 0) {
        return true;
    }
    return request->authenticate(espUser.c_str(), espPassword.c_str());
}

bool WebServer::authenticate(AsyncWebServerRequest *request) {
    if (isAuthorized(request)) return true;
    request->requestAuthentication();
    return false;
}

void WebServer::setupRoutes() {
    // Menu page
    server->on("/", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleRoot(request);
    });

    // Status JSON
    server->on("/status", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleStatus(request);
    });

    // WiFi page
    server->on("/wifi", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleWiFiPage(request);
    });

    // Save WiFi
    server->on("/wifi", HTTP_POST, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleSaveWiFi(request);
    });

    // Credentials management page
    server->on("/auth", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleAuthPage(request);
    });

    // Save credentials
    server->on("/auth", HTTP_POST, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleSaveAuth(request);
    });

    // Firmware update page: one section per update method that is compiled in
    server->on("/update", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleUpdatePage(request);
    });

#if UPDATE_ENABLE_ARDUINO_OTA
    // Former OTA page, now a section of the update page
    server->on("/ota", HTTP_GET, [](AsyncWebServerRequest *request) {
        request->redirect("/update");
    });

    // Open the ArduinoOTA window
    server->on("/ota", HTTP_POST, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleOpenOtaWindow(request);
    });
#endif

#if UPDATE_ENABLE_WEB_UPLOAD
    // Firmware upload (POST UPDATE_WEB_UPLOAD_PATH): the endpoint belongs to the update module, the check of the
    // credentials stays here.
    if (updateUpload) {
        updateUpload->attach(*server, [this](AsyncWebServerRequest *request) { return isAuthorized(request); });
    }
#endif

    // MQTT page
    server->on("/mqtt", HTTP_GET, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleMQTTPage(request);
    });

    // Save MQTT
    server->on("/mqtt", HTTP_POST, [this](AsyncWebServerRequest *request) {
        if (!authenticate(request)) return;
        handleSaveMQTT(request);
    });

    // Static files (CSS, JS)
    server->on("/style.css", HTTP_GET, [this](AsyncWebServerRequest *request) {
        handleSendStyle(request);
    });

    // Static files (CSS, JS)
    server->on("/common.js", HTTP_GET, [this](AsyncWebServerRequest *request) {
        handleSendJS(request);
    });

    // 404
    server->onNotFound([this](AsyncWebServerRequest *request) {
        handleNotFound(request);
    });
}

void WebServer::handleRoot(AsyncWebServerRequest *request) {
    String html = F(R"(
<!DOCTYPE html>
<html lang='en'>
    <head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>Menu</title>
    <style>
        body { font-family: Arial, sans-serif; background-color: #f4f4f9; color: #333; margin: 0; padding: 20px; }
        h1 { text-align: center; color: #4CAF50; }
        ul { list-style-type: none; padding: 0; max-width: 400px; margin: 20px auto; }
        li { margin: 10px 0; }
        .menu a { display: block; text-align: center; padding: 10px; background-color: #4CAF50; color: white; text-decoration: none; border-radius: 4px; }
        .menu a:hover { background-color: #45a049; }
        .info { max-width:400px; margin:10px auto; font-size:12px; color:#888; text-align:center}
        .info a { text-align: center; margin: 3px; text-decoration: none; color: #4CAF50; }
        .info a:hover { text-decoration: underline; }
    </style>
</head>
<body>
    <h1>Menu</h1>
    <ul class='menu'>
        <li><a href='/wifi'>WiFi Settings</a></li>
        <li><a href='/auth'>User Settings</a></li>
        <li><a href='/mqtt'>Mqtt Settings</a></li>
        <li><a href='/update'>Firmware Update</a></li>
    </ul>
    <div class='info'>
        <b>Version:</b> ")");
    html += VERSION;
    html += F(R"("<br>
        <b>credit:</b> Created by <b>vampi62</b>. Visit <a href='https://github.com/vampi62/electrostore'>Github Project</a> for more information.</b>
    </div>
</body>
</html>
)");

    request->send(200, "text/html", html);
}

void WebServer::handleStatus(AsyncWebServerRequest *request) {
    StaticJsonDocument<640> doc;
    doc["uptime"] = millis() / 1000;
#if defined(ESP32)
    doc["espModel"] = ESP.getChipModel();
#elif defined(ESP8266)
    doc["espModel"] = ESP.getChipId();
#endif
#if UPDATE_ENABLE_ARDUINO_OTA
    if (updateOta) {
        doc["OTAWait"] = updateOta->isWindowOpen();
        doc["OTATime"] = UPDATE_OTA_WINDOW_MS / 1000;
        doc["OTARemainingTime"] = updateOta->getRemainingSeconds();
    }
#endif
    // Whatever the method that receives it (the OTA* names are historical)
    doc["OTAUploading"] = updater->busy();
    doc["OTAError"] = String(updater->lastError());
    doc["OTAPercentage"] = updater->progress();
    doc["updateState"] = UpdateManager::stateName(updater->state());
    doc["updateMethod"] = updater->method();
    doc["versionLedStore"] = VERSION;
    doc["wifiSignalStrength"] = String(WiFi.RSSI());
#if defined(ESP32)
    doc["WifiConnectionMode"] = (WiFi.getMode() == WIFI_MODE_AP) ? "AP" : "STA";
#elif defined(ESP8266)
    doc["WifiConnectionMode"] = (WiFi.getMode() == WIFI_AP) ? "AP" : "STA";
#endif
    doc["wifiSSID"] = WiFi.SSID();
    doc["wifiIP"] = WiFi.localIP().toString();
    doc["wifiStatus"] = (WiFi.status() == WL_CONNECTED) ? "Connected" : "Disconnected";
    doc["wifiMAC"] = WiFi.macAddress();
    String jsonResponse;
    serializeJson(doc, jsonResponse);
    request->send(200, "application/json", jsonResponse);
}

void WebServer::handleWiFiPage(AsyncWebServerRequest *request) {
    String curSsid = wifiManager->getSsid();
    bool hasPwd = wifiManager->hasPassword();
    String html =
        String(F("<!DOCTYPE html><html lang='en'><head><meta charset='UTF-8'>"
        "<meta name='viewport' content='width=device-width,initial-scale=1'>"
        "<title>WiFi Settings</title><link rel='stylesheet' href='/style.css'>"
        "</head><body><h1>WiFi Settings</h1><div id='notification'></div>"
        "<div class='card'>"
        "<div class='fg'><label>SSID</label>"
        "<input type='text' id='ssid' value='")) + curSsid + F("' maxlength='50'></div>"
        "<div class='fg'><input type='checkbox' id='usePwd' onchange='tglPwd()' ") +
        String(hasPwd ? "checked" : "") +
        F("> Password required</div>"
        "<div class='fg'><label>Password</label>"
        "<input type='password' id='pwd' maxlength='50' ") +
        String(hasPwd ? "placeholder='&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;'" : "disabled") +
        F("></div>"
        "<button onclick='save()'>Save &amp; Restart</button></div>"
        "<a class='back' href='/'>&#8592; Back</a>"
        "<div class='card'>"
        "<b>IP:</b> ") + WiFi.localIP().toString() +
        " &nbsp; <b>MAC:</b> " + WiFi.macAddress() +
        F("<br><b>Current SSID:</b> ") + WiFi.SSID() +
        F(" &nbsp; <b>Signal:</b> <span id='rssi'>") + String(WiFi.RSSI()) + " dBm</span>";
    html += "<br><b>Mode:</b> ";
#if defined(ESP32)
    html += WiFi.getMode() == WIFI_MODE_AP ? "AP" : "STA";
#elif defined(ESP8266)
    html += WiFi.getMode() == WIFI_AP ? "AP" : "STA";
#endif
    html +=
        F("</div>"
        "<script src='/common.js'></script><script>"
        "function tglPwd(){var f=document.getElementById('pwd');"
        "f.disabled=!document.getElementById('usePwd').checked;f.value='';}"
        "function save(){var s=document.getElementById('ssid').value;"
        "var p=document.getElementById('usePwd').checked?document.getElementById('pwd').value:'';"
        "apiPost('/wifi',{ssid:s,password:p});}"
        "setInterval(function(){fetch('/status').then(function(r){return r.json()})"
        ".then(function(d){document.getElementById('rssi').innerText=d.wifiSignalStrength+' dBm';});},5000);"
        "</script></body></html>");
    request->send(200, "text/html", html);
}

void WebServer::handleSaveWiFi(AsyncWebServerRequest *request) {
    if (!request->hasParam("ssid", true)) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Missing ssid parameter\"}");
        return;
    }
    String ssid     = request->getParam("ssid", true)->value();
    String password = request->hasParam("password", true) ? request->getParam("password", true)->value() : "";
    wifiManager->saveCredentials(ssid, password);
    request->send(200, "application/json", "{\"status\":\"ok\",\"msg\":\"Credentials saved. Restarting...\"}");
    delay(1000);
    ESP.restart();
}

void WebServer::handleAuthPage(AsyncWebServerRequest *request) {
    bool hasCred = (espPassword.length() > 0);
    bool isAP    = (wifiManager->getCurrentMode() == WIFI_CONN_AP);
    String html =
        F("<!DOCTYPE html><html lang='en'><head><meta charset='UTF-8'>"
        "<meta name='viewport' content='width=device-width,initial-scale=1'>"
        "<title>Access Management</title><link rel='stylesheet' href='/style.css'>"
        "</head><body><h1>Access Management</h1><div id='notification'></div>");
    if (isAP)
        html += F("<div class='alert alert-warn'>&#9888; AP mode: authentication disabled.</div>");
    else if (!hasCred)
        html += F("<div class='alert alert-info'>&#9432; No credentials configured. Free access.</div>");
    html +=
        F("<div class='card'>"
        "<div class='fg'><label>Username</label>"
        "<input type='text' id='usr' maxlength='50'></div>"
        "<div class='fg'><label>New password</label>"
        "<input type='password' id='np' maxlength='50'></div>"
        "<div class='fg'><label>Confirm password</label>"
        "<input type='password' id='cp' maxlength='50'></div>");
    if (hasCred && !isAP)
        html += F("<div class='fg'><label>Old password</label>"
                "<input type='password' id='op' maxlength='50'></div>");
    html +=
        F("<button onclick='save()'>Save</button></div>"
        "<a class='back' href='/'>&#8592; Back</a>"
        "<script src='/common.js'></script><script>"
        "function save(){"
        "var d={user:document.getElementById('usr').value,"
        "newpass:document.getElementById('np').value,"
        "confirmpass:document.getElementById('cp').value};");
    if (hasCred && !isAP)
        html += F("var op=document.getElementById('op');if(op)d.oldpass=op.value;");
    html += F("apiPost('/auth',d);}"
            "</script></body></html>");
    request->send(200, "text/html", html);
}

void WebServer::handleSaveAuth(AsyncWebServerRequest *request) {
    if (!request->hasParam("user", true) ||
        !request->hasParam("newpass", true) ||
        !request->hasParam("confirmpass", true)) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Missing parameters\"}");
        return;
    }
    String newUser  = request->getParam("user",        true)->value();
    String newPass  = request->getParam("newpass",     true)->value();
    String confPass = request->getParam("confirmpass", true)->value();
    if (newUser.indexOf(':') >= 0) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid username (no ':')\"}");
        return;
    }
    if (newPass != confPass) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Passwords do not match\"}");
        return;
    }
    bool isAP = (wifiManager->getCurrentMode() == WIFI_CONN_AP);
    if (espPassword.length() > 0 && !isAP) {
        if (!request->hasParam("oldpass", true)) {
            request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Old password required\"}");
            return;
        }
        if (request->getParam("oldpass", true)->value() != espPassword) {
            request->send(401, "application/json", "{\"status\":\"error\",\"msg\":\"Incorrect old password\"}");
            return;
        }
    }
    espUser     = newUser;
    espPassword = newPass;
    StorageManager::saveAuth(espUser, espPassword);
#if UPDATE_ENABLE_ARDUINO_OTA
    if (updateOta) updateOta->setPassword(espPassword);
#endif
    request->send(200, "application/json", "{\"status\":\"ok\",\"msg\":\"Credentials updated successfully\"}");
}


// Badge of an update state: the same labels are used by the script of the page, keep them in step.
static String updateBadge(UpdateState state) {
    switch (state) {
        case UpdateState::Receiving: return F("<span id='upState' class='badge badge-warn'>In progress</span>");
        case UpdateState::Success:   return F("<span id='upState' class='badge badge-ok'>Installed</span>");
        case UpdateState::Failed:    return F("<span id='upState' class='badge badge-err'>Failed</span>");
        default:                     return F("<span id='upState' class='badge badge-ok'>Ready</span>");
    }
}

void WebServer::handleUpdatePage(AsyncWebServerRequest *request) {
    String lastErr = updater->lastError();
    String method  = updater->method();
    String html =
        String(F("<!DOCTYPE html><html lang='en'><head><meta charset='UTF-8'>"
        "<meta name='viewport' content='width=device-width,initial-scale=1'>"
        "<title>Firmware Update</title><link rel='stylesheet' href='/style.css'>"
        "</head><body><h1>Firmware Update</h1><div id='notification'></div>"
        "<div class='card'><h2>Status</h2>"
        "<p><b>Version:</b> " VERSION "</p>"
        "<p><b>Update:</b> ")) + updateBadge(updater->state()) +
        F(" <small id='upMethod'>") + (method.length() ? "(" + method + ")" : String("")) + F("</small></p>"
        "<div class='progress'><div class='progress-bar' id='upPb' style='width:") + String(updater->progress()) + F("%'></div></div>"
        "<p id='upErr' style='color:#e53935;font-size:13px'>") + lastErr + "</p></div>";

#if UPDATE_ENABLE_WEB_UPLOAD
    if (updateUpload) {
        html +=
            F("<div class='card'><h2>Upload a firmware file</h2>"
            "<div class='fg'><label>Firmware (.bin, or .bin.gz on ESP8266)</label>"
            "<input type='file' id='fw' accept='.bin,.gz'>"
            "<small>Use the file built for this board. The device restarts once it is installed.</small></div>"
            "<button id='upBtn' onclick='upload()'>Upload &amp; Install</button></div>");
    }
#endif
#if UPDATE_ENABLE_ARDUINO_OTA
    if (updateOta) {
        bool winOpen = updateOta->isWindowOpen();
        html +=
            String(F("<div class='card'><h2>Wireless upload (PlatformIO)</h2>"
            "<p><b>Window:</b> <span id='otaWin' class='badge ")) + String(winOpen ? "badge-ok'>Open" : "badge-err'>Closed") + F("</span></p>"
            "<p><b>Remaining:</b> <span id='otaRem'>") + String(updateOta->getRemainingSeconds()) + F("</span> s</p>"
            "<button class='btn-blue' onclick='openWin()'>Open OTA window (") + String(UPDATE_OTA_WINDOW_MS / 1000) + " s)</button></div>";
    }
#endif

    html +=
        F("<a class='back' href='/'>&#8592; Back</a>"
        "<script src='/common.js'></script><script>"
        "var uploading=false;"
        "var ST={idle:['Ready','badge-ok'],receiving:['In progress','badge-warn'],success:['Installed','badge-ok'],failed:['Failed','badge-err']};"
        "function setPb(p){document.getElementById('upPb').style.width=p+'%';}"
        "function refresh(){fetch('/status',{cache:'no-store'}).then(function(r){return r.json()}).then(function(d){"
        "var s=ST[d.updateState]||ST.idle,b=document.getElementById('upState');b.className='badge '+s[1];b.innerText=s[0];"
        "document.getElementById('upMethod').innerText=d.updateMethod?'('+d.updateMethod+')':'';"
        "document.getElementById('upErr').innerText=d.OTAError||'';"
        "if(!uploading)setPb(d.OTAPercentage||0);"
        "var rem=document.getElementById('otaRem');if(rem)rem.innerText=d.OTARemainingTime||0;"
        "var w=document.getElementById('otaWin');if(w){w.className='badge '+(d.OTAWait?'badge-ok':'badge-err');w.innerText=d.OTAWait?'Open':'Closed';}"
        "}).catch(function(){});}"
        "setInterval(refresh,2000);");
#if UPDATE_ENABLE_ARDUINO_OTA
    html += F("function openWin(){apiPost('/ota',{},function(){setTimeout(refresh,500)});}");
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
    html += F(R"JS(
function waitReboot(){setTimeout(function poll(){fetch('/status',{cache:'no-store'}).then(function(){location.href='/';}).catch(function(){setTimeout(poll,1500);});},6000);}
function upload(){
  var f=document.getElementById('fw').files[0],btn=document.getElementById('upBtn');
  if(!f){showNotification('Select a .bin file first',false);return;}
  if(!/\.bin(\.gz)?$/i.test(f.name)){showNotification('The file must be a .bin firmware',false);return;}
  if(!confirm('Install '+f.name+' ('+Math.round(f.size/1024)+' KB) and restart the device?'))return;
  var fd=new FormData();fd.append('firmware',f,f.name);
  var x=new XMLHttpRequest();
  btn.disabled=true;uploading=true;setPb(0);
  x.open('POST',')JS" UPDATE_WEB_UPLOAD_PATH R"JS(');
  x.upload.onprogress=function(e){if(e.lengthComputable)setPb(Math.round(e.loaded*100/e.total));};
  x.onload=function(){
    var d={};try{d=JSON.parse(x.responseText);}catch(e){}
    var ok=x.status===200&&d.status==='ok';
    showNotification(d.msg||('Error '+x.status),ok);
    uploading=false;
    if(ok){setPb(100);waitReboot();}else{btn.disabled=false;refresh();}
  };
  x.onerror=function(){uploading=false;btn.disabled=false;showNotification('Connection lost during the upload',false);};
  x.send(fd);
}
)JS");
#endif
    html += F("</script></body></html>");
    request->send(200, "text/html", html);
}

#if UPDATE_ENABLE_ARDUINO_OTA
void WebServer::handleOpenOtaWindow(AsyncWebServerRequest *request) {
    if (!updateOta) {
        request->send(404, "application/json", "{\"status\":\"error\",\"msg\":\"OTA update not available\"}");
        return;
    }
    updateOta->openWindow(UPDATE_OTA_WINDOW_MS);
    StaticJsonDocument<96> doc;
    doc["status"] = "ok";
    doc["msg"] = String(F("OTA window opened for ")) + String(UPDATE_OTA_WINDOW_MS / 1000) + "s";
    String out; serializeJson(doc, out);
    request->send(200, "application/json", out);
}
#endif

// Empty (automatic) or a hostname / IP address. Also prevents HTML injection when the value is shown again.
static bool isValidNtpServer(const String& value) {
    if (value.length() > MQTT_NTP_MAX_LENGTH) return false;
    for (unsigned int i = 0; i < value.length(); i++) {
        const char c = value[i];
        if (!isalnum((unsigned char)c) && c != '.' && c != '-' && c != ':') return false;
    }
    return true;
}

void WebServer::handleMQTTPage(AsyncWebServerRequest *request) {
    bool   connected = mqttManager->isConnected();
    String server    = mqttManager->getServer();
    int    port      = mqttManager->getPort();
    String user      = mqttManager->getUser();
    bool   hasPwd    = mqttManager->hasPassword();
    String topic     = mqttManager->getRawTopic();
    bool   tls       = mqttManager->getTls();
    String ca        = mqttManager->getCa();
    String ntp       = mqttManager->getNtpServer();
    String badge = connected
        ? F("<span class='badge badge-ok'>Connected</span>")
        : F("<span class='badge badge-err'>Disconnected</span>");
    String html =
        String(F("<!DOCTYPE html><html lang='en'><head><meta charset='UTF-8'>"
        "<meta name='viewport' content='width=device-width,initial-scale=1'>"
        "<title>MQTT Settings</title><link rel='stylesheet' href='/style.css'>"
        "</head><body><h1>MQTT Settings</h1><div id='notification'></div>"
        "<div class='card'><b>Status:</b> ")) + badge + F("</div>"
        "<div class='card'>"
        "<div class='fg'><label>Server</label>"
        "<input type='text' id='ms' value='") + server + F("' maxlength='100' placeholder='192.168.x.x or hostname'></div>"
        "<div class='fg'><label>Port</label>"
        "<input type='number' id='mp' value='") + String(port > 0 ? port : (tls ? MQTT_DEFAULT_TLS_PORT : MQTT_DEFAULT_PORT)) + F("' min='1' max='65535'></div>"
        "<div class='fg'><label><input type='checkbox' id='mtls' onchange='tglTls()'") + String(tls ? " checked" : "") + F("> Use TLS (encrypted connection)</label>"
        "<small>Optional. Enable it when the broker is reached through a reverse proxy that terminates TLS "
        "(e.g. Traefik with Let&#39;s Encrypt, port 8883): no certificate upload is needed. "
        "The server name must match the certificate, so use a hostname (not an IP address).</small></div>"
        "<div id='tlsBox'><div class='fg'><label>NTP server <small>(optional)</small></label>"
        "<input type='text' id='mntp' value='") + ntp + "' maxlength='" + String(MQTT_NTP_MAX_LENGTH) + F("' placeholder='Empty: from DHCP, else " MQTT_NTP_SERVER_1 "'>"
        "<small>Used to set the clock, needed to check the certificate.</small></div>"
        "<div class='fg'><label>Custom CA certificate (PEM) <small>(optional)</small></label>"
        "<textarea id='mca' rows='6' maxlength='") + String(MQTT_CA_MAX_LENGTH) + F("' placeholder='Leave empty to trust the Let&#39;s Encrypt root (ISRG Root X1)'>") + ca + F("</textarea></div></div>"
        "<div class='fg'><label>User</label>"
        "<input type='text' id='mu' value='") + user + F("' maxlength='50'></div>"
        "<div class='fg'>");
    if (hasPwd) {
        html +=
            F("<input type='checkbox' id='chgPwd' onchange='tglPwd()'> Change password<br>"
            "<input type='password' id='mpwd' maxlength='50' "
            "placeholder='&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;&#9679;' disabled>");
    } else {
        html += F("<label>Password</label><input type='password' id='mpwd' maxlength='50'>");
    }
    html +=
        String(F("</div>"
        "<div class='fg'><label>Topic <small>(without prefix &quot;")) +
        String(MQTT_BASE_TOPIC) + F("/&quot;)</small></label>"
        "<input type='text' id='mt' value='") + topic + F("' maxlength='100'></div>"
        "<button onclick='save()'>Save &amp; Connect</button></div>"
        "<a class='back' href='/'>&#8592; Back</a>"
        "<script src='/common.js'></script><script>"
        "function tglPwd(){var f=document.getElementById('mpwd');"
        "f.disabled=!document.getElementById('chgPwd').checked;if(f.disabled)f.value='';}"
        "function tglTls(){var on=document.getElementById('mtls').checked;"
        "document.getElementById('tlsBox').style.display=on?'block':'none';"
        "var p=document.getElementById('mp');"
        "if(on&&p.value=='") + String(MQTT_DEFAULT_PORT) + "')p.value='" + String(MQTT_DEFAULT_TLS_PORT) + F("';"
        "else if(!on&&p.value=='") + String(MQTT_DEFAULT_TLS_PORT) + "')p.value='" + String(MQTT_DEFAULT_PORT) + F("';}"
        "tglTls();"
        "function save(){"
        "var d={server:document.getElementById('ms').value,"
        "port:document.getElementById('mp').value,"
        "user:document.getElementById('mu').value,"
        "topic:document.getElementById('mt').value,"
        "tls:document.getElementById('mtls').checked?'1':'0',"
        "ca:document.getElementById('mca').value,"
        "ntp:document.getElementById('mntp').value};");
    if (hasPwd) {
        html +=
            F("var chg=document.getElementById('chgPwd')&&document.getElementById('chgPwd').checked;"
            "if(chg){d.changePassword='1';d.password=document.getElementById('mpwd').value;}");
    } else {
        html += F("d.changePassword='1';d.password=document.getElementById('mpwd').value;");
    }
    html += F("apiPost('/mqtt',d);}"
            "</script></body></html>");
    request->send(200, "text/html", html);
}

void WebServer::handleSaveMQTT(AsyncWebServerRequest *request) {
    if (!request->hasParam("server", true) ||
        !request->hasParam("port",   true) ||
        !request->hasParam("topic",  true)) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Missing parameters (server, port, topic)\"}");
        return;
    }
    String server = request->getParam("server", true)->value();
    int    port   = request->getParam("port",   true)->value().toInt();
    String user   = request->hasParam("user",  true) ? request->getParam("user",  true)->value() : "";
    String topic  = request->getParam("topic", true)->value();
    bool   tls    = request->hasParam("tls", true) && request->getParam("tls", true)->value() == "1";
    String ca     = request->hasParam("ca",  true) ? request->getParam("ca",  true)->value() : "";
    ca.trim();
    String ntp    = request->hasParam("ntp", true) ? request->getParam("ntp", true)->value() : "";
    ntp.trim();
    if (!isValidNtpServer(ntp)) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid NTP server (hostname or IP address)\"}");
        return;
    }
    if (!tls) {
        ca = ""; // the CA is only meaningful with TLS
    }
    if (server.isEmpty()) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid server\"}");
        return;
    }
    if (port < 1 || port > 65535) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid port (1-65535)\"}");
        return;
    }
    if (topic.isEmpty()) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid topic\"}");
        return;
    }
    if (!ca.isEmpty() && (ca.length() > MQTT_CA_MAX_LENGTH || ca.indexOf("-----BEGIN CERTIFICATE-----") < 0)) {
        request->send(400, "application/json", "{\"status\":\"error\",\"msg\":\"Invalid CA certificate (PEM, max " + String(MQTT_CA_MAX_LENGTH) + " bytes)\"}");
        return;
    }
    // If changePassword=1, use the new password; otherwise keep the existing one from storage
    String password;
    bool changePassword = request->hasParam("changePassword", true) &&
                          request->getParam("changePassword", true)->value() == "1";
    if (changePassword) {
        password = request->hasParam("password", true) ? request->getParam("password", true)->value() : "";
    } else {
        String _s, _u, _t, _ntp; int _p; bool _tls;
        StorageManager::loadMQTTConfig(_s, _p, _u, password, _t, _tls, _ntp);
    }
    mqttManager->saveCredentials(server, port, user, password, topic, tls, ca, ntp);
    // A TLS handshake can take several seconds (and needs NTP): do not block the web server task with it,
    // the periodic reconnection in handleConnection() establishes the connection.
    bool ok = !tls && mqttManager->connectToMQTT(server, port, user, password, topic, MQTT_CLIENT_PREFIX);
    StaticJsonDocument<192> doc;
    doc["status"] = "ok";
    doc["msg"] = ok
        ? ("MQTT connected to " + server + ":" + String(port))
        : ("Credentials saved. Auto-reconnecting in " + String(MQTT_RECONNECT_INTERVAL / 1000) + "s" + (tls ? " (TLS)" : ""));
    String out; serializeJson(doc, out);
    request->send(200, "application/json", out);
}

static const char STYLE_CSS[] PROGMEM = R"(
    body{font-family:Arial,sans-serif;background:#f4f4f9;color:#333;margin:0;padding:20px}
h1{text-align:center;color:#4CAF50}
h2{color:#4CAF50;font-size:1.05em;margin:0 0 14px}
a{text-decoration:none;color:#4CAF50}
a:hover{text-decoration:underline}
.back{display:block;text-align:center;margin:15px}
.menu{list-style:none;padding:0;max-width:400px;margin:20px auto}
.menu li{margin:10px 0}
.menu a{display:block;text-align:center;padding:10px;background:#4CAF50;color:#fff;text-decoration:none;border-radius:4px}
.menu a:hover{background:#45a049}
#notification{max-width:400px;display:none;padding:10px;margin:15px auto;border-radius:5px;font-size:14px;text-align:center}
.card{max-width:400px;margin:15px auto;background:#fff;padding:20px;border-radius:8px;box-shadow:0 2px 6px rgba(0,0,0,.12)}
.fg{margin-bottom:14px}
label{display:block;margin-bottom:4px;font-weight:bold;font-size:14px}
input[type=text],input[type=password],input[type=number],textarea{width:calc(100% - 18px);padding:8px;border:1px solid #ccc;border-radius:4px;font-size:14px}
textarea{font-family:monospace;font-size:12px}
input[type=checkbox]{margin-right:6px}
button{width:100%;padding:10px;background:#4CAF50;color:#fff;border:none;border-radius:4px;cursor:pointer;font-size:15px;margin-top:6px}
button:hover{background:#45a049}
.btn-blue{background:#1976D2}
.btn-blue:hover{background:#1565C0}
.alert{padding:10px;margin:15px auto;border-radius:5px;font-size:14px;text-align:center;max-width:400px}
.alert-info{background:#cce5ff;color:#004085}
.alert-warn{background:#fff3cd;color:#856404}
.badge{display:inline-block;padding:2px 9px;border-radius:10px;font-size:13px;font-weight:bold}
.badge-ok{background:#d4edda;color:#155724}
.badge-err{background:#f8d7da;color:#721c24}
.badge-warn{background:#fff3cd;color:#856404}
.progress{background:#e0e0e0;border-radius:4px;height:18px;overflow:hidden}
.progress-bar{height:100%;background:#4CAF50;border-radius:4px;transition:width .4s}
.footer{max-width:400px;margin:10px auto;font-size:12px;color:#888;text-align:center}
.footer a{color:#4CAF50}

    )";

void WebServer::handleSendStyle(AsyncWebServerRequest *request) {
    request->send(200, "text/css", reinterpret_cast<const uint8_t*>(STYLE_CSS), sizeof(STYLE_CSS) - 1);
}

static const char COMMON_JS[] PROGMEM = R"(
    function showNotification(msg,ok){
  var n=document.getElementById('notification');
  if(!n)return;
  n.innerText=msg;
  n.style.background=ok?'#4CAF50':'#e53935';
  n.style.color='#fff';
  n.style.display='block';
  if(ok)setTimeout(function(){n.style.display='none'},3000);
}
function apiPost(url,data,cb){
  var body=Object.keys(data).map(function(k){
    return encodeURIComponent(k)+'='+encodeURIComponent(data[k]);
  }).join('&');
  fetch(url,{method:'POST',headers:{'Content-Type':'application/x-www-form-urlencoded'},body:body})
    .then(function(r){return r.json()})
    .then(function(d){
      if(d.status==='ok'){showNotification(d.msg||'Saved',true);if(cb)cb(d);}
      else showNotification(d.msg||'Error',false);
    })
    .catch(function(e){showNotification('Error: '+e.message,false);});
}
)";

void WebServer::handleSendJS(AsyncWebServerRequest *request) {
    request->send(200, "application/javascript", reinterpret_cast<const uint8_t*>(COMMON_JS), sizeof(COMMON_JS) - 1);
}

void WebServer::handleNotFound(AsyncWebServerRequest *request) {
    request->send(404, "text/plain", "Page not found");
}

void WebServer::stop() {
    server->end();
}