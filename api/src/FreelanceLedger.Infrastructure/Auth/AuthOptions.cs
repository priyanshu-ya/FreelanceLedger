namespace FreelanceLedger.Infrastructure.Auth;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>Signs access tokens and keys the OTP hashes. At least 32 characters. Never committed.</summary>
    public string SigningKey { get; set; } = "";
    public string Issuer { get; set; } = "freelanceledger";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
    public int OtpMinutes { get; set; } = 5;
    public int OtpMaxAttempts { get; set; } = 5;
    public int OtpMaxRequestsPerWindow { get; set; } = 3;
    public int OtpWindowMinutes { get; set; } = 10;

    /// <summary>
    /// For a trial deployment without email: this one address or number signs in with <see cref="DemoCode"/> and is
    /// sent nothing. Anyone who knows both can read that account. Leave empty for real records.
    /// </summary>
    public string DemoLogin { get; set; } = "";
    public string DemoCode { get; set; } = "";
}
