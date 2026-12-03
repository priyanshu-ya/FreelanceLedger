using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Domain.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Clients;

public sealed record ClientInput(string Name, string? Phone, string? Email, string? Notes, decimal? DefaultRate);

public sealed record ClientDto(Guid Id, string Name, string? Phone, string? Email, string? Notes, decimal? DefaultRate);

public sealed class ClientInputValidator : AbstractValidator<ClientInput>
{
    public ClientInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(20).Matches(@"^\+?[0-9 ()\-]{6,20}$")
            .When(x => !string.IsNullOrWhiteSpace(x.Phone)).WithMessage("Enter a valid phone number.");
        RuleFor(x => x.Email).MaximumLength(254).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.DefaultRate!.Value).Amount().When(x => x.DefaultRate is not null).OverridePropertyName("DefaultRate");
    }
}

public static class ClientEndpoints
{
    public static void MapClients(this IEndpointRouteBuilder api)
    {
        var clients = api.MapGroup("/clients").WithTags("Clients");

        clients.MapGet("", async (string? search, int? page, int? pageSize, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Clients.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(c => EF.Functions.ILike(c.Name, Paging.Like(search), @"\"));
            return await query.OrderBy(c => c.Name).ThenBy(c => c.Id)
                .Select(c => new ClientDto(c.Id, c.Name, c.Phone, c.Email, c.Notes, c.DefaultRate))
                .ToPageAsync(page, pageSize, ct);
        });

        clients.MapGet("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
            ToDto(await FindAsync(db, id, ct)));

        clients.MapPost("", async (ClientInput body, AppDbContext db, CancellationToken ct) =>
        {
            var client = new Client { Name = body.Name.Trim() };
            Apply(client, body);
            db.Clients.Add(client);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/clients/{client.Id}", ToDto(client));
        }).Validate<ClientInput>();

        clients.MapPut("/{id:guid}", async (Guid id, ClientInput body, AppDbContext db, CancellationToken ct) =>
        {
            var client = await FindAsync(db, id, ct);
            Apply(client, body);
            await db.SaveChangesAsync(ct);
            return ToDto(client);
        }).Validate<ClientInput>();

        clients.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var client = await FindAsync(db, id, ct);
            var invoices = db.Invoices.Where(i => i.ClientId == id).WithPaid(db);
            var unsettled = await invoices.AnyAsync(x =>
                x.Invoice.State == InvoiceState.Draft ||
                (x.Invoice.State == InvoiceState.Sent && x.Paid < x.Invoice.Total), ct);
            if (unsettled) throw new DomainException("This client has draft or unpaid invoices.");
            if (await db.Projects.AnyAsync(p => p.ClientId == id &&
                    (p.Status == ProjectStatus.Active || p.Status == ProjectStatus.OnHold), ct))
                throw new DomainException("This client has projects in progress.");
            db.Clients.Remove(client);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static async Task<Client> FindAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Client");

    private static void Apply(Client client, ClientInput body)
    {
        client.Name = body.Name.Trim();
        client.Phone = body.Phone.Clean();
        client.Email = body.Email.Clean()?.ToLowerInvariant();
        client.Notes = body.Notes.Clean();
        client.DefaultRate = body.DefaultRate;
    }

    private static ClientDto ToDto(Client c) => new(c.Id, c.Name, c.Phone, c.Email, c.Notes, c.DefaultRate);

    /// <summary>Names for a set of clients, including deleted ones that old records still point to.</summary>
    public static Task<Dictionary<Guid, string>> NamesAsync(AppDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        return db.Clients.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).AsNoTracking()
            .Where(c => wanted.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }
}
