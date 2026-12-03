using FreelanceLedger.Domain.Identity;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace FreelanceLedger.Infrastructure.Notifications;

public interface IOtpSender
{
    bool Supports(OtpChannel channel);
    Task SendAsync(LoginIdentifier to, string code, TimeSpan validFor, CancellationToken ct);
}

/// <summary>Development only: writes the code to the server log instead of sending it.</summary>
public sealed class ConsoleOtpSender(ILogger<ConsoleOtpSender> log) : IOtpSender
{
    public bool Supports(OtpChannel channel) => true;

    public Task SendAsync(LoginIdentifier to, string code, TimeSpan validFor, CancellationToken ct)
    {
        log.LogWarning("DEVELOPMENT sign-in code for {Identifier}: {Code}", to.Value, code);
        return Task.CompletedTask;
    }
}

public sealed class SmtpOptions
{
    public const string Section = "Smtp";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
}

/// <summary>Email only. SMS needs a provider and DLT registration; add another IOtpSender for it.</summary>
public sealed class SmtpOtpSender(IOptions<SmtpOptions> options) : IOtpSender
{
    public bool Supports(OtpChannel channel) => channel == OtpChannel.Email;

    public async Task SendAsync(LoginIdentifier to, string code, TimeSpan validFor, CancellationToken ct)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(o.From));
        message.To.Add(MailboxAddress.Parse(to.Value));
        message.Subject = "Your FreelanceLedger sign-in code";
        message.Body = new TextPart("plain")
        {
            Text = $"Your sign-in code is {code}. It expires in {validFor.TotalMinutes:0} minutes.\n\n" +
                   "If you did not ask for it, ignore this email.",
        };

        using var client = new SmtpClient();
        await client.ConnectAsync(o.Host, o.Port, o.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
        if (o.Username.Length > 0) await client.AuthenticateAsync(o.Username, o.Password, ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
