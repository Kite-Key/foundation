namespace KiteKey.Hosting.Auth;

/// <summary>
/// Verified identity extracted from a shared SSO session cookie.
/// </summary>
public sealed record SharedSsoUser(
    string Subject,
    string Email,
    string? DisplayName,
    string? AvatarUrl,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt);
