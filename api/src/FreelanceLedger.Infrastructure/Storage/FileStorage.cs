using System.Security.Cryptography;
using FreelanceLedger.Domain.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FreelanceLedger.Infrastructure.Storage;

/// <summary>Where uploaded bytes live. Implement this again for S3 or Azure Blob.</summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, CancellationToken ct);
    Stream OpenRead(string key);
}

public sealed class LocalDiskStorage(IConfiguration config, IHostEnvironment environment) : IFileStorage
{
    private string Root => Path.GetFullPath(
        config["Storage:Path"] ?? Path.Combine(environment.ContentRootPath, "data", "uploads"));

    public async Task SaveAsync(string key, Stream content, CancellationToken ct)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        await content.CopyToAsync(file, ct);
    }

    public Stream OpenRead(string key)
    {
        var path = Resolve(key);
        return File.Exists(path) ? File.OpenRead(path) : throw new NotFoundException("File");
    }

    private string Resolve(string key)
    {
        var path = Path.GetFullPath(Path.Combine(Root, key));
        return path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new InvalidOperationException("Storage key escapes the storage folder.");
    }
}

public static class ProofImage
{
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>The type is read from the bytes; the file name and declared type are not trusted.</summary>
    public static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ("image/jpeg", ".jpg");
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ("image/png", ".png");
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return ("image/webp", ".webp");
        return null;
    }

    public static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
