using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Projects;

public sealed record ProjectInput(
    Guid ClientId, string Title, BillingType BillingType, decimal TotalAmount, ProjectStatus Status, DateOnly? Deadline);

public sealed record MilestoneInput(string Name, decimal Amount, DateOnly? DueDate);

public sealed record MilestoneDto(Guid Id, string Name, decimal Amount, DateOnly? DueDate);

public sealed record ProjectDto(
    Guid Id, Guid ClientId, string ClientName, string Title, BillingType BillingType, decimal TotalAmount,
    ProjectStatus Status, DateOnly? Deadline, IReadOnlyList<MilestoneDto> Milestones);

public sealed class ProjectInputValidator : AbstractValidator<ProjectInput>
{
    public ProjectInputValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty().WithMessage("Choose a client.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.BillingType).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.TotalAmount).Amount();
        RuleFor(x => x.Deadline!.Value).BusinessDate().When(x => x.Deadline is not null).OverridePropertyName("Deadline");
    }
}

public sealed class MilestoneInputValidator : AbstractValidator<MilestoneInput>
{
    public MilestoneInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Amount).Amount().GreaterThan(0);
        RuleFor(x => x.DueDate!.Value).BusinessDate().When(x => x.DueDate is not null).OverridePropertyName("DueDate");
    }
}

public static class ProjectEndpoints
{
    public static void MapProjects(this IEndpointRouteBuilder api)
    {
        var projects = api.MapGroup("/projects").WithTags("Projects");

        projects.MapGet("", async (Guid? clientId, string? status, string? search, int? page, int? pageSize,
            AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Projects.AsNoTracking().Include(p => p.Milestones).AsQueryable();
            if (clientId is not null) query = query.Where(p => p.ClientId == clientId);
            if (Rules.Filter<ProjectStatus>(status) is { } wanted) query = query.Where(p => p.Status == wanted);
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(p => EF.Functions.ILike(p.Title, Paging.Like(search), @"\"));
            var result = await query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).ToPageAsync(page, pageSize, ct);
            var names = await ClientEndpoints.NamesAsync(db, result.Items.Select(p => p.ClientId), ct);
            return new Page<ProjectDto>(result.Items.Select(p => ToDto(p, names[p.ClientId])).ToList(),
                result.Total, result.PageNumber, result.PageSize);
        });

        projects.MapGet("/{id:guid}", (Guid id, AppDbContext db, CancellationToken ct) => ReadAsync(db, id, ct));

        projects.MapPost("", async (ProjectInput body, AppDbContext db, CancellationToken ct) =>
        {
            await RequireClientAsync(db, body.ClientId, ct);
            var project = new Project { Title = body.Title.Trim() };
            Apply(project, body);
            db.Projects.Add(project);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{project.Id}", await ReadAsync(db, project.Id, ct));
        }).Validate<ProjectInput>();

        projects.MapPut("/{id:guid}", async (Guid id, ProjectInput body, AppDbContext db, CancellationToken ct) =>
        {
            var project = await FindAsync(db, id, ct);
            if (project.ClientId != body.ClientId)
            {
                await RequireClientAsync(db, body.ClientId, ct);
                if (await db.Invoices.AnyAsync(i => i.ProjectId == id, ct))
                    throw new DomainException("This project has invoices, so its client cannot change.");
            }
            Apply(project, body);
            await db.SaveChangesAsync(ct);
            return await ReadAsync(db, id, ct);
        }).Validate<ProjectInput>();

        projects.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.Include(p => p.Milestones).FirstOrDefaultAsync(p => p.Id == id, ct)
                          ?? throw new NotFoundException("Project");
            var milestoneIds = project.Milestones.Select(m => m.Id).ToList();
            if (await db.Current().AnyAsync(x => x.Payment.VoidedAt == null && x.Version.MilestoneId != null
                    && milestoneIds.Contains(x.Version.MilestoneId.Value), ct))
                throw new DomainException("Payments are recorded against this project's milestones, so it cannot be deleted.");
            // Drafts can still change, so they are unlinked; otherwise they could no longer be saved.
            foreach (var draft in await db.Invoices.Where(i => i.ProjectId == id && i.State == InvoiceState.Draft).ToListAsync(ct))
                (draft.ProjectId, draft.MilestoneId) = (null, null);
            var now = clock.GetUtcNow();
            foreach (var milestone in project.Milestones) milestone.DeletedAt = now;
            project.DeletedAt = now;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        projects.MapPost("/{id:guid}/milestones", async (Guid id, MilestoneInput body, AppDbContext db, CancellationToken ct) =>
        {
            await FindAsync(db, id, ct);
            var last = await db.Milestones.Where(m => m.ProjectId == id).MaxAsync(m => (int?)m.Position, ct) ?? -1;
            var milestone = new Milestone { ProjectId = id, Name = body.Name.Trim(), Position = last + 1 };
            Apply(milestone, body);
            db.Milestones.Add(milestone);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{id}", await ReadAsync(db, id, ct));
        }).Validate<MilestoneInput>();

        projects.MapPut("/{id:guid}/milestones/{milestoneId:guid}",
            async (Guid id, Guid milestoneId, MilestoneInput body, AppDbContext db, CancellationToken ct) =>
            {
                Apply(await FindMilestoneAsync(db, id, milestoneId, ct), body);
                await db.SaveChangesAsync(ct);
                return await ReadAsync(db, id, ct);
            }).Validate<MilestoneInput>();

        projects.MapDelete("/{id:guid}/milestones/{milestoneId:guid}",
            async (Guid id, Guid milestoneId, AppDbContext db, CancellationToken ct) =>
            {
                var milestone = await FindMilestoneAsync(db, id, milestoneId, ct);
                if (await db.Current().AnyAsync(x => x.Payment.VoidedAt == null && x.Version.MilestoneId == milestoneId, ct))
                    throw new DomainException("Payments are recorded against this milestone, so it cannot be deleted.");
                foreach (var draft in await db.Invoices.Where(i => i.MilestoneId == milestoneId && i.State == InvoiceState.Draft).ToListAsync(ct))
                    draft.MilestoneId = null;
                db.Milestones.Remove(milestone);
                await db.SaveChangesAsync(ct);
                return await ReadAsync(db, id, ct);
            });
    }

    private static async Task<Project> FindAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        await db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Project");

    private static async Task<Milestone> FindMilestoneAsync(AppDbContext db, Guid projectId, Guid id, CancellationToken ct)
    {
        await FindAsync(db, projectId, ct);
        return await db.Milestones.FirstOrDefaultAsync(m => m.Id == id && m.ProjectId == projectId, ct)
               ?? throw new NotFoundException("Milestone");
    }

    private static async Task RequireClientAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        if (!await db.Clients.AnyAsync(c => c.Id == id, ct)) throw new NotFoundException("Client");
    }

    private static void Apply(Project project, ProjectInput body)
    {
        project.ClientId = body.ClientId;
        project.Title = body.Title.Trim();
        project.BillingType = body.BillingType;
        project.TotalAmount = body.TotalAmount;
        project.Status = body.Status;
        project.Deadline = body.Deadline;
    }

    private static void Apply(Milestone milestone, MilestoneInput body)
    {
        milestone.Name = body.Name.Trim();
        milestone.Amount = body.Amount;
        milestone.DueDate = body.DueDate;
    }

    private static async Task<ProjectDto> ReadAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().Include(p => p.Milestones).FirstOrDefaultAsync(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Project");
        var names = await ClientEndpoints.NamesAsync(db, [project.ClientId], ct);
        return ToDto(project, names[project.ClientId]);
    }

    private static ProjectDto ToDto(Project p, string clientName) => new(
        p.Id, p.ClientId, clientName, p.Title, p.BillingType, p.TotalAmount, p.Status, p.Deadline,
        p.Milestones.OrderBy(m => m.Position).Select(m => new MilestoneDto(m.Id, m.Name, m.Amount, m.DueDate)).ToList());
}
