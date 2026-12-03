using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Numbering;
using FreelanceLedger.Infrastructure.Notifications;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using FreelanceLedger.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Infrastructure;

namespace FreelanceLedger.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<Actor>();
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var config = provider.GetRequiredService<IConfiguration>();
            // A terminal opened before FL_DB was saved does not have it yet, so also read the saved
            // Windows user setting. Other systems return null for that.
            var connection = config.GetConnectionString("Default") ?? config["FL_DB"]
                ?? Environment.GetEnvironmentVariable("FL_DB", EnvironmentVariableTarget.User);
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("No database configured. Set FL_DB or ConnectionStrings__Default.");
            options.UseNpgsql(connection).UseSnakeCaseNamingConvention();
        });

        services.AddSingleton<ConsoleOtpSender>();
        services.AddSingleton<SmtpOtpSender>();
        services.AddSingleton<IOtpSender>(provider =>
            provider.GetRequiredService<IConfiguration>()["Otp:Delivery"] == "console"
                ? provider.GetRequiredService<ConsoleOtpSender>()
                : provider.GetRequiredService<SmtpOtpSender>());
        services.AddScoped<AuthService>();
        services.AddScoped<NumberAllocator>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<PaymentService>();
        services.AddSingleton<IFileStorage, LocalDiskStorage>();

        QuestPDF.Settings.License = LicenseType.Community;
        // Client names may use scripts the bundled font lacks: fall back to installed fonts instead of failing.
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
        return services;
    }
}
