# ESP8266 on a 1 MB flash: an update only fits if the new image is stored compressed next to the running one.
# This script shrinks the firmware, produces firmware.bin.gz and makes the OTA upload send that file.
import gzip

Import("env")

FS_START = 0xEB000  # end of the area shared by the running and the new image (eagle.flash.1m64.ld)
SECTOR = 4096

# printf / scanf with floats are linked in by default and not used by this firmware (about 16 KB).
flags, kept, i = list(env["LINKFLAGS"]), [], 0
while i < len(flags):
    if flags[i] == "-u" and i + 1 < len(flags) and flags[i + 1] in ("_printf_float", "_scanf_float"):
        i += 2
        continue
    kept.append(flags[i])
    i += 1
env.Replace(LINKFLAGS=kept)


def compress(source, target, env):
    path = env.subst("$BUILD_DIR/${PROGNAME}.bin")
    with open(path, "rb") as f:
        image = f.read()
    packed = gzip.compress(image, 9, mtime=0)
    with open(path + ".gz", "wb") as f:
        f.write(packed)

    def sectors(size):
        return (size + SECTOR - 1) // SECTOR * SECTOR

    margin = FS_START - sectors(len(image)) - sectors(len(packed))
    print("firmware.bin.gz: %d bytes, OTA margin: %d KB" % (len(packed), margin // 1024))
    if margin < 0:
        print("WARNING: firmware too big to be updated over the air on a 1 MB ESP8266")


env.AddPostAction("$BUILD_DIR/${PROGNAME}.bin", compress)

if env.subst("$UPLOAD_PROTOCOL") == "espota":
    env.Replace(UPLOADCMD=env["UPLOADCMD"].replace("$SOURCE", '"${SOURCE}.gz"'))
    env.AddPreAction("upload", compress)
