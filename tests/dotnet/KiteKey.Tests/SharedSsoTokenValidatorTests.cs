using KiteKey.Hosting.Auth;

namespace KiteKey.Tests;

public sealed class SharedSsoTokenValidatorTests
{
    private const string Secret = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void CreateAndValidate_RoundTripsValidToken()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var user = new SharedSsoUser(
            Subject: "google-sub-123",
            Email: "WhiteTC2@gmail.com",
            DisplayName: "Taylor White",
            AvatarUrl: "https://example.com/avatar.png",
            IssuedAt: now,
            ExpiresAt: now.AddDays(30));

        var token = SharedSsoTokenValidator.CreateToken(user, Secret);
        var options = new SharedSsoOptions
        {
            SigningSecret = Secret,
            AllowedEmails = ["whitetc2@gmail.com"]
        };

        var valid = SharedSsoTokenValidator.TryValidate(token, options, out var parsed, now.AddMinutes(5));

        Assert.True(valid);
        Assert.NotNull(parsed);
        Assert.Equal("google-sub-123", parsed.Subject);
        Assert.Equal("whitetc2@gmail.com", parsed.Email);
        Assert.Equal("Taylor White", parsed.DisplayName);
        Assert.Equal("https://example.com/avatar.png", parsed.AvatarUrl);
    }

    [Fact]
    public void TryValidate_RejectsTamperedToken()
    {
        var now = DateTimeOffset.UtcNow;
        var user = new SharedSsoUser("sub-1", "whitetc2@gmail.com", "Taylor", null, now, now.AddHours(1));
        var token = SharedSsoTokenValidator.CreateToken(user, Secret);
        var tampered = token[..^2] + (token[^1] == 'A' ? "BB" : "AA");

        var valid = SharedSsoTokenValidator.TryValidate(tampered, new SharedSsoOptions { SigningSecret = Secret }, out var parsed, now);

        Assert.False(valid);
        Assert.Null(parsed);
    }

    [Fact]
    public void TryValidate_RejectsExpiredToken()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var user = new SharedSsoUser("sub-1", "whitetc2@gmail.com", "Taylor", null, now.AddHours(-2), now.AddHours(-1));
        var token = SharedSsoTokenValidator.CreateToken(user, Secret);

        var valid = SharedSsoTokenValidator.TryValidate(token, new SharedSsoOptions { SigningSecret = Secret }, out _, now);

        Assert.False(valid);
    }

    [Fact]
    public void TryValidate_RejectsDisallowedEmail()
    {
        var now = DateTimeOffset.UtcNow;
        var user = new SharedSsoUser("sub-1", "stranger@example.com", "Stranger", null, now, now.AddHours(1));
        var token = SharedSsoTokenValidator.CreateToken(user, Secret);

        var options = new SharedSsoOptions
        {
            SigningSecret = Secret,
            AllowedEmails = ["whitetc2@gmail.com"]
        };

        var valid = SharedSsoTokenValidator.TryValidate(token, options, out _, now);

        Assert.False(valid);
    }
}
