using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Common;

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);

public static class Paging
{
    public const int DefaultSize = 25;
    public const int MaxSize = 100;

    public static (int Page, int Size) Clamp(int? page, int? pageSize) =>
        (Math.Clamp(page ?? 1, 1, 100_000), Math.Clamp(pageSize ?? DefaultSize, 1, MaxSize));

    public static async Task<Page<T>> ToPageAsync<T>(this IQueryable<T> query, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Clamp(page, pageSize);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new(items, total, number, size);
    }

    /// <summary>A case-insensitive "contains" pattern with the user's wildcards taken literally.</summary>
    public static string Like(string search) =>
        "%" + search.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}
