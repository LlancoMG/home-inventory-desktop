using System.Collections.Concurrent;
using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Barcodes;

/// <summary>
/// Caché en memoria delante de <see cref="IBarcodeLookup"/>. Guarda los aciertos
/// 24 h y los códigos desconocidos 1 h para no repetir consultas al servicio
/// externo; los fallos de red no se cachean.
/// </summary>
public sealed class CachedBarcodeLookup : IBarcodeLookup
{
    public static readonly TimeSpan success_ttl = TimeSpan.FromHours(24);
    public static readonly TimeSpan not_found_ttl = TimeSpan.FromHours(1);
    public const int max_entries = 500;

    private readonly IBarcodeLookup _inner;
    private readonly IClock _clock;
    private readonly ConcurrentDictionary<string, CacheEntry> _cache =
        new(StringComparer.Ordinal);

    public CachedBarcodeLookup(IBarcodeLookup inner, IClock clock)
    {
        _inner = inner;
        _clock = clock;
    }

    public async Task<Result<BarcodeProductDto>> LookupAsync(
        string barcode,
        CancellationToken cancellation_token = default)
    {
        var key = barcode.Trim();
        if (_cache.TryGetValue(key, out var cached) && cached.ExpiresAt > _clock.UtcNow)
        {
            return cached.Product is null
                ? Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound)
                : Result<BarcodeProductDto>.Success(cached.Product);
        }

        var result = await _inner.LookupAsync(key, cancellation_token);
        if (result.IsSuccess && result.Value is not null)
        {
            Store(key, result.Value, success_ttl);
        }
        else if (result.Error?.Code == BarcodeErrors.NotFound.Code)
        {
            Store(key, null, not_found_ttl);
        }

        return result;
    }

    private void Store(string key, BarcodeProductDto? product, TimeSpan time_to_live)
    {
        if (_cache.Count >= max_entries)
        {
            PruneExpired();
        }

        if (_cache.Count >= max_entries)
        {
            _cache.Clear();
        }

        _cache[key] = new CacheEntry(product, _clock.UtcNow.Add(time_to_live));
    }

    private void PruneExpired()
    {
        var now = _clock.UtcNow;
        foreach (var pair in _cache.Where(pair => pair.Value.ExpiresAt <= now).ToList())
        {
            _cache.TryRemove(pair.Key, out _);
        }
    }

    private sealed record CacheEntry(BarcodeProductDto? Product, DateTimeOffset ExpiresAt);
}
