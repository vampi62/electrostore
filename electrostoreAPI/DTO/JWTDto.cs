namespace ElectrostoreAPI.Dto;

public record Jwt
{
    public required string token { get; init; }
    public DateTime expire_date_token { get; init; }
    public required string refresh_token { get; init; }
    public DateTime expire_date_refresh_token { get; init; }
    public Guid token_id { get; init; }
    public Guid refresh_token_id { get; init; }
    public DateTime created_at { get; init; }
}

public record LoginResponse
{
    public required string token { get; init; }
    public DateTime expire_date_token { get; init; }
    public required string refresh_token { get; init; }
    public DateTime expire_date_refresh_token { get; init; }
    public required ReadUserDto user { get; init; }
}

public class JwtSettings
{
    public const int MinKeyLengthBytes = 32;

    public byte[] GetSigningKey()
    {
        var keyBytes = System.Text.Encoding.ASCII.GetBytes(Key ?? string.Empty);
        if (keyBytes.Length < MinKeyLengthBytes)
        {
            throw new InvalidOperationException($"Jwt:Key must be at least {MinKeyLengthBytes} bytes long (current: {keyBytes.Length}). Generate a longer random key.");
        }
        return keyBytes;
    }

    public required string Key { get; set; }
    public required string Issuer { get; set; }
    public required string Audience { get; set; }
    public int ExpireDays { get; set; }
}

public record ErrorDetail
{
    public required string reason { get; init; }
    public required object data { get; init; }
}

public record SsoUrlResponse
{
    public required string auth_url { get; init; }
    public required string state { get; init; }
}