using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using FreelanceLedger.Infrastructure.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Files;

public sealed record FileDto(Guid Id, string ContentType, long SizeBytes, string Sha256);

public static class FileEndpoints
{
    public static void MapFiles(this IEndpointRouteBuilder api)
    {
        var files = api.MapGroup("/files").WithTags("Files");

        // Antiforgery protects cookie sign-in; these requests carry a bearer token instead.
        files.MapPost("", async (IFormFile file, AppDbContext db, IFileStorage storage, CancellationToken ct) =>
        {
            if (file.Length is 0 or > ProofImage.MaxBytes) throw new DomainException("Choose a photo of up to 5 MB.");
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            var type = ProofImage.Detect(bytes) ?? throw new DomainException("Only JPEG, PNG or WebP photos can be attached.");

            var name = Path.GetFileName(file.FileName);
            var stored = new StoredFile
            {
                StorageKey = "",
                OriginalName = name.Length > 200 ? name[^200..] : name,
                ContentType = type.ContentType,
                SizeBytes = bytes.Length,
                Sha256 = ProofImage.Sha256(bytes),
            };
            stored.StorageKey = $"{db.CurrentTenantId:N}/{stored.Id:N}{type.Extension}";
            await storage.SaveAsync(stored.StorageKey, new MemoryStream(bytes), ct);
            db.Files.Add(stored);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/files/{stored.Id}", new FileDto(stored.Id, stored.ContentType, stored.SizeBytes, stored.Sha256));
        }).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(ProofImage.MaxBytes + 64 * 1024));

        files.MapGet("/{id:guid}", async (Guid id, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct) =>
        {
            var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct) ?? throw new NotFoundException("File");
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Stream(storage.OpenRead(file.StorageKey), file.ContentType);
        });
    }
}
