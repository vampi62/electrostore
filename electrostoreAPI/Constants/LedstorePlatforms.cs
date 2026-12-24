namespace ElectrostoreAPI.Constants;

/// <summary>Platforms a ledstore firmware can be built for. Must match <c>FIRMWARE_PLATFORM</c> in the ledstore code.</summary>
public static class LedstorePlatforms
{
    public const string Esp32 = "esp32";
    public const string Esp8266 = "esp8266";
    public static readonly string[] All = [Esp32, Esp8266];

    /// <summary>
    /// Firmware version charset: it ends up in a file name, a URL and an MQTT payload, and is also the value the
    /// ledstore reports back (injected by the CI workflow, same pattern).
    /// </summary>
    public const string VersionPattern = @"^[A-Za-z0-9][A-Za-z0-9._-]*$";
    public const string VersionErrorMessage = "{0} must start with a letter or a digit and contain only letters, digits, '.', '_' and '-'.";
}
