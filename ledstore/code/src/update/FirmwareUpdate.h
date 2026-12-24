#ifndef FIRMWARE_UPDATE_H
#define FIRMWARE_UPDATE_H

// Single include of the firmware update module: the core and every method that is enabled.
// (see README.md in this folder, and UpdateConfig.h for the options)

#include "UpdateConfig.h"
#include "UpdateManager.h"

#if UPDATE_ENABLE_ARDUINO_OTA
  #include "UpdateArduinoOTA.h"
#endif
#if UPDATE_ENABLE_HTTP_PULL
  #include "UpdateHttpPull.h"
#endif
#if UPDATE_ENABLE_WEB_UPLOAD
  #include "UpdateWebUpload.h"
#endif

#endif
