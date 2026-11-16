using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Barcodes;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class CachedBarcodeLookupTests
{
    private static readonly BarcodeProductDto nutella = new(
        "3017620422003",
        "Nutella",
        "Ferrero",
        "400 g",
        null,
        "Open Food Facts");

    [Fact]
    public async Task LookupAsync_Success_IsCachedFor24Hours()
    {
        var inner = new RecordingLookup((_, _) => Success(nutella));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        var first = await cache.LookupAsync(nutella.Barcode);
        clock.UtcNow = clock.UtcNow.Add(CachedBarcodeLookup.success_ttl)
            .Subtract(TimeSpan.FromSeconds(1));
        var second = await cache.LookupAsync(nutella.Barcode);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Same(nutella, second.Value);
        Assert.Equal(1, inner.CallCount);

        clock.UtcNow = clock.UtcNow.Add(TimeSpan.FromSeconds(2));
        await cache.LookupAsync(nutella.Barcode);
        Assert.Equal(2, inner.CallCount);
    }

    [Fact]
    public async Task LookupAsync_NotFound_IsCachedForOneHour()
    {
        var inner = new RecordingLookup(
            (_, _) => Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        await cache.LookupAsync("0000000000000");
        clock.UtcNow = clock.UtcNow.Add(CachedBarcodeLookup.not_found_ttl)
            .Subtract(TimeSpan.FromSeconds(1));
        var second = await cache.LookupAsync("0000000000000");

        Assert.True(second.IsFailure);
        Assert.Equal(BarcodeErrors.NotFound.Code, second.Error!.Code);
        Assert.Equal(1, inner.CallCount);

        clock.UtcNow = clock.UtcNow.Add(TimeSpan.FromSeconds(2));
        await cache.LookupAsync("0000000000000");
        Assert.Equal(2, inner.CallCount);
    }

    [Fact]
    public async Task LookupAsync_Unavailable_IsNotCached()
    {
        var inner = new RecordingLookup(
            (_, _) => Result<BarcodeProductDto>.Failure(BarcodeErrors.Unavailable));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        await cache.LookupAsync("3017620422003");
        var second = await cache.LookupAsync("3017620422003");

        Assert.True(second.IsFailure);
        Assert.Equal(BarcodeErrors.Unavailable.Code, second.Error!.Code);
        Assert.Equal(2, inner.CallCount);
    }

    [Fact]
    public async Task LookupAsync_TrimsKeyBeforeCaching()
    {
        var inner = new RecordingLookup((_, _) => Success(nutella));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        await cache.LookupAsync(" 3017620422003 ");
        await cache.LookupAsync("3017620422003");

        Assert.Equal(1, inner.CallCount);
        Assert.Equal("3017620422003", inner.Codes.Single());
    }

    [Fact]
    public async Task LookupAsync_WhenFullWithoutExpiredEntries_ClearsAndKeepsWorking()
    {
        var inner = new RecordingLookup(
            (code, _) => code == "extra"
                ? Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound)
                : Success(nutella));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        for (var index = 0; index < CachedBarcodeLookup.max_entries; index++)
        {
            await cache.LookupAsync($"code-{index}");
        }

        await cache.LookupAsync("extra");
        await cache.LookupAsync("code-0");

        Assert.Equal(CachedBarcodeLookup.max_entries + 2, inner.CallCount);
    }

    [Fact]
    public async Task LookupAsync_WhenFullWithExpiredEntries_PrunesThem()
    {
        var inner = new RecordingLookup((_, _) => Success(nutella));
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var cache = new CachedBarcodeLookup(inner, clock);

        for (var index = 0; index < CachedBarcodeLookup.max_entries; index++)
        {
            await cache.LookupAsync($"code-{index}");
        }

        clock.UtcNow = clock.UtcNow.Add(CachedBarcodeLookup.success_ttl)
            .Add(TimeSpan.FromSeconds(1));
        await cache.LookupAsync("extra");

        Assert.Equal(CachedBarcodeLookup.max_entries + 1, inner.CallCount);
    }

    private static Result<BarcodeProductDto> Success(BarcodeProductDto product) =>
        Result<BarcodeProductDto>.Success(product);

    private sealed class RecordingLookup : IBarcodeLookup
    {
        private readonly Func<string, CancellationToken, Result<BarcodeProductDto>> _handler;

        public RecordingLookup(
            Func<string, CancellationToken, Result<BarcodeProductDto>> handler)
        {
            _handler = handler;
        }

        public int CallCount { get; private set; }

        public List<string> Codes { get; } = new();

        public Task<Result<BarcodeProductDto>> LookupAsync(
            string barcode,
            CancellationToken cancellation_token = default)
        {
            CallCount++;
            Codes.Add(barcode);
            return Task.FromResult(_handler(barcode, cancellation_token));
        }
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
