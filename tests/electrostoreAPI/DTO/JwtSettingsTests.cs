using ElectrostoreAPI.Dto;
using Xunit;

namespace ElectrostoreAPI.Tests.DTO;

public class JwtSettingsTests
{
    private static JwtSettings CreateSettings(string key) => new()
    {
        Key = key,
        Issuer = "issuer",
        Audience = "audience"
    };

    [Theory]
    [InlineData("")]
    [InlineData("default_key_value")]
    [InlineData("0123456789012345678901234567890")] // 31 bytes
    public void GetSigningKey_ShouldThrow_WhenKeyIsShorterThan32Bytes(string key)
    {
        var settings = CreateSettings(key);

        var exception = Assert.Throws<InvalidOperationException>(() => settings.GetSigningKey());

        Assert.Contains("32", exception.Message);
    }

    [Theory]
    [InlineData("01234567890123456789012345678901")] // exactly 32 bytes
    [InlineData("a-much-longer-random-key-0123456789-abcdefghijklmnopqrstuvwxyz")]
    public void GetSigningKey_ShouldReturnKeyBytes_WhenKeyIsAtLeast32Bytes(string key)
    {
        var settings = CreateSettings(key);

        var bytes = settings.GetSigningKey();

        Assert.Equal(System.Text.Encoding.ASCII.GetBytes(key), bytes);
    }
}
