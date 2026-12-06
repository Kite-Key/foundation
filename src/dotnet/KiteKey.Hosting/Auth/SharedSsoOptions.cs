namespace KiteKey.Hosting.Auth;

/// <summary>
/// Configuration for validating a shared single sign-on (SSO) cookie minted by a central auth gateway.
/// </summary>
public sealed class SharedSsoOptions
{
    public const string SectionName = "Sso";

    /// <summary>
    /// Cookie name carrying the signed HS256 JWT. Defaults to <c>tcw_sso</c>.
    /// </summary>
    public string CookieName { get; set; } = "tcw_sso";

    /// <summary>
    /// Shared HMAC-SHA256 signing secret (UTF-8, at least 32 characters recommended).
    /// When empty, shared SSO validation and redirect are disabled.
    /// </summary>
    public string SigningSecret { get; set; } = string.Empty;

    /// <summary>
    /// Expected JWT <c>iss</c> claim. Defaults to <c>https://taylorchasewhite.com</c>.
    /// </summary>
    public string Issuer { get; set; } = "https://taylorchasewhite.com";

    /// <summary>
    /// Central login endpoint path or URL used to initiate SSO (e.g. <c>/auth/login</c>).
    /// </summary>
    public string LoginUrl { get; set; } = "/auth/login";

    /// <summary>
    /// Central logout endpoint path or URL (e.g. <c>/auth/logout</c>).
    /// </summary>
    public string LogoutUrl { get; set; } = "/auth/logout";

    /// <summary>
    /// Optional cookie domain to clear on logout (e.g. <c>.taylorchasewhite.com</c>).
    /// </summary>
    public string? CookieDomain { get; set; }

    /// <summary>
    /// Optional email allowlist. When non-empty, only emails in this list are accepted.
    /// </summary>
    public List<string> AllowedEmails { get; set; } = [];

    /// <summary>
    /// Clock skew tolerance when checking <c>exp</c> and <c>nbf</c>. Defaults to 2 minutes.
    /// </summary>
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// True when <see cref="SigningSecret"/> is configured.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(SigningSecret);
}
