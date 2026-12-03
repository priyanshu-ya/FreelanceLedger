using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FreelanceLedger.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build the model; adding a migration never connects.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("FL_DB") ?? "Host=localhost;Database=freelanceledger";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection).UseSnakeCaseNamingConvention().Options;
        return new AppDbContext(options, new TenantContext(), TimeProvider.System, new Auditing.Actor());
    }
}
