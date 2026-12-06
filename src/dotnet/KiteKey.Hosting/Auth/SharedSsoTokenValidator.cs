using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KiteKey.Hosting.Auth;

/// <summary>
/// Creates and validates compact HS256 JWT tokens for shared-cookie SSO across apps on the same root domain.
/// Uses only .NET BCL cryptography with zero external package dependencies.
/// </summary>
public static class SharedSsoTokenValidator
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly byte[] HeaderBytes = Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}""");

    /// <summary>
    /// Creates a signed HS256 JWT for the given user.
    /// </summary>
    public static string CreateToken(
        SharedSsoUser user,
        string signingSecret,
        string issuer = "https://taylorchasewhite.com")
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrWhiteSpace(signingSecret))
            throw new ArgumentException("Signing secret is required.", nameof(signingSecret));

        var payload = new SsoJwtPayload
        {
            Iss = issuer,
            Sub = user.Subject,
            Email = user.Email.Trim().ToLowerInvariant(),
            Name = user.DisplayName,
            Picture = user.AvatarUrl,
            Iat = user.IssuedAt.ToUnixTimeSeconds(),
            Exp = user.ExpiresAt.ToUnixTimeSeconds()
        };

        var headerSegment = Base64Url.EncodeToString(HeaderBytes);
        var payloadSegment = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions));
        var signingInput = $"{headerSegment}.{payloadSegment}";

        var keyBytes = Encoding.UTF8.GetBytes(signingSecret);
        var sigBytes = HMACSHA256.HashData(keyBytes, Encoding.UTF8.GetBytes(signingInput));
        var sigSegment = Base64Url.EncodeToString(sigBytes);

        return $"{signingInput}.{sigSegment}";
    }

    /// <summary>
    /// Validates a compact HS256 JWT against <paramref name="options"/> and extracts the verified user.
    /// </summary>
    public static bool TryValidate(
        string? token,
        SharedSsoOptions options,
        out SharedSsoUser? user,
        DateTimeOffset? now = null)
    {
        user = null;
        if (string.IsNullOrWhiteSpace(token) || options is null || !options.IsEnabled)
            return false;

        var firstDot = token.IndexOf('.');
        if (firstDot <= 0) return false;
        var secondDot = token.IndexOf('.', firstDot + 1);
        if (secondDot <= firstDot + 1 || token.IndexOf('.', secondDot + 1) >= 0)
            return false;

        var headerSegment = token.AsSpan(0, firstDot);
        var payloadSegment = token.AsSpan(firstDot + 1, secondDot - firstDot - 1);
        var sigSegment = token.AsSpan(secondDot + 1);

        byte[] headerRaw;
        try
        {
            headerRaw = Base64Url.DecodeFromChars(headerSegment);
        }
        catch (FormatException)
        {
            return false;
        }

        SsoJwtHeader? header;
        try
        {
            header = JsonSerializer.Deserialize<SsoJwtHeader>(headerRaw, JsonOptions);
        }
        catch (JsonException)
        {
            return false;
        }

        if (!string.Equals(header?.Alg, "HS256", StringComparison.Ordinal))
            return false;

        byte[] providedSig;
        try
        {
            providedSig = Base64Url.DecodeFromChars(sigSegment);
        }
        catch (FormatException)
        {
            return false;
        }

        var signingInput = Encoding.UTF8.GetBytes(token.AsSpan(0, secondDot).ToString());
        var expectedSig = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.SigningSecret), signingInput);

        if (providedSig.Length != expectedSig.Length ||
            !CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
        {
            return false;
        }

        byte[] payloadRaw;
        try
        {
            payloadRaw = Base64Url.DecodeFromChars(payloadSegment);
        }
        catch (FormatException)
        {
            return false;
        }

        SsoJwtPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SsoJwtPayload>(payloadRaw, JsonOptions);
        }
        catch (JsonException)
        {
            return false;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Email) || string.IsNullOrWhiteSpace(payload.Sub))
            return false;

        if (!string.IsNullOrWhiteSpace(options.Issuer) &&
            !string.Equals(payload.Iss, options.Issuer, StringComparison.Ordinal))
        {
            return false;
        }

        var current = now ?? DateTimeOffset.UtcNow;
        var skewSeconds = (long)Math.Max(0, options.ClockSkew.TotalSeconds);
        var nowUnix = current.ToUnixTimeSeconds();

        if (payload.Exp <= 0 || nowUnix > payload.Exp + skewSeconds)
            return false;

        if (payload.Nbf.HasValue && nowUnix + skewSeconds < payload.Nbf.Value)
            return false;

        var normalizedEmail = payload.Email.Trim().ToLowerInvariant();
        if (options.AllowedEmails.Count > 0 &&
            !options.AllowedEmails.Any(e => string.Equals(e.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        user = new SharedSsoUser(
            Subject: payload.Sub,
            Email: normalizedEmail,
            DisplayName: payload.Name,
            AvatarUrl: payload.Picture,
            IssuedAt: DateTimeOffset.FromUnixTimeSeconds(payload.Iat),
            ExpiresAt: DateTimeOffset.FromUnixTimeSeconds(payload.Exp));
        return true;
    }

    private sealed class SsoJwtHeader
    {
        public string? Alg { get; set; }
        public string? Typ { get; set; }
    }

    private sealed class SsoJwtPayload
    {
        public string? Iss { get; set; }
        public string? Sub { get; set; }
        public string? Email { get; set; }
        public string? Name { get; set; }
        public string? Picture { get; set; }
        public long Iat { get; set; }
        public long? Nbf { get; set; }
        public long Exp { get; set; }
    }
}
