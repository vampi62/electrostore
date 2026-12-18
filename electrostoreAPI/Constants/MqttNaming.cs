namespace ElectrostoreAPI.Constants;

/// <summary>
/// Rules for <c>mqtt_name_store</c>. This value is used as the Mosquitto username, as a topic level
/// (<c>electrostore/{name}/leds</c>) and as the <c>%u</c> substitution in the broker ACL: it must never contain
/// MQTT wildcards (<c>+</c>, <c>#</c>), topic separators (<c>/</c>), the passwd-file separator (<c>:</c>),
/// whitespace or shell metacharacters.
/// </summary>
public static class MqttNaming
{
    public const string NamePattern = @"^[A-Za-z0-9][A-Za-z0-9._-]*$";
    public const string NameErrorMessage = "{0} must start with a letter or a digit and contain only letters, digits, '.', '_' and '-'.";
}
