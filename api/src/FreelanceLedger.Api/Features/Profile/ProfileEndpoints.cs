using System.Security.Claims;
using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Profile;

public sealed record ProfileDto(
    string? DisplayName, string? Email, string? Phone, string? BusinessName,
    string? Address, string? Pan, string? Gstin, string? UpiId, string? BankDetails);

public sealed record ProfileUpdate(
    string? DisplayName, string? BusinessName, string? Address,
    string? Pan, string? Gstin, string? UpiId, string? BankDetails);

public sealed class ProfileUpdateValidator : AbstractValidator<ProfileUpdate>
{
    public ProfileUpdateValidator()
    {
        RuleFor(x => x.DisplayName).MaximumLength(200);
        RuleFor(x => x.BusinessName).MaximumLength(200);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.BankDetails).MaximumLength(500);
        RuleFor(x => x.Pan).Matches("^[A-Za-z]{5}[0-9]{4}[A-Za-z]$")
            .When(x => !string.IsNullOrWhiteSpace(x.Pan)).WithMessage("PAN looks like ABCDE1234F.");
        RuleFor(x => x.Gstin).Matches("^[0-9]{2}[A-Za-z]{5}[0-9]{4}[A-Za-z][0-9A-Za-z]{3}$")
            .When(x => !string.IsNullOrWhiteSpace(x.Gstin)).WithMessage("GSTIN is 15 characters.");
        RuleFor(x => x.UpiId).MaximumLength(100).Matches(@"^[\w.\-]+@[\w.\-]+$")
            .When(x => !string.IsNullOrWhiteSpace(x.UpiId)).WithMessage("UPI ID looks like name@bank.");
    }
}

public static class ProfileEndpoints
{
    public static void MapProfile(this IEndpointRouteBuilder api)
    {
        var me = api.MapGroup("/me").WithTags("Profile");

        me.MapGet("", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
            Results.Ok(await ReadAsync(principal.UserId(), db, ct)));

        me.MapPut("", async (ProfileUpdate body, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var id = principal.UserId();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("User");
            var tenant = await db.Tenants.SingleAsync(ct);
            user.DisplayName = Clean(body.DisplayName);
            tenant.BusinessName = Clean(body.BusinessName);
            tenant.Address = Clean(body.Address);
            tenant.Pan = Clean(body.Pan)?.ToUpperInvariant();
            tenant.Gstin = Clean(body.Gstin)?.ToUpperInvariant();
            tenant.UpiId = Clean(body.UpiId);
            tenant.BankDetails = Clean(body.BankDetails);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ReadAsync(id, db, ct));
        }).Validate<ProfileUpdate>();
    }

    private static async Task<ProfileDto> ReadAsync(Guid userId, AppDbContext db, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("User");
        var t = await db.Tenants.AsNoTracking().SingleAsync(ct);
        return new(user.DisplayName, user.Email, user.Phone, t.BusinessName, t.Address, t.Pan, t.Gstin, t.UpiId, t.BankDetails);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
