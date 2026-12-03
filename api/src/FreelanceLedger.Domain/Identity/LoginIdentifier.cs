using System.Net.Mail;
using System.Text.RegularExpressions;
using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Identity;

/// <summary>A normalised email address or phone number (E.164).</summary>
public sealed partial record LoginIdentifier(string Value, OtpChannel Channel)
{
    public static LoginIdentifier Parse(string? input) =>
        TryParse(input, out var parsed)
            ? parsed
            : throw new DomainException("Enter a valid email address or mobile number.");

    public static bool TryParse(string? input, out LoginIdentifier identifier)
    {
        identifier = null!;
        var text = input?.Trim() ?? "";
        if (text.Length is 0 or > 254) return false;

        if (text.Contains('@'))
        {
            var email = text.ToLowerInvariant();
            if (!MailAddress.TryCreate(email, out var address) || address.Address != email) return false;
            if (!address.Host.Contains('.')) return false;
            identifier = new(email, OtpChannel.Email);
            return true;
        }

        var phone = Separators().Replace(text, "");
        if (IndianMobile().IsMatch(phone)) phone = "+91" + phone[^10..];
        else if (!International().IsMatch(phone)) return false;
        identifier = new(phone, OtpChannel.Sms);
        return true;
    }

    [GeneratedRegex(@"[\s\-()]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^(\+91|91|0)?[6-9]\d{9}$")]
    private static partial Regex IndianMobile();

    [GeneratedRegex(@"^\+(?!91)[1-9]\d{7,14}$")]
    private static partial Regex International();
}
