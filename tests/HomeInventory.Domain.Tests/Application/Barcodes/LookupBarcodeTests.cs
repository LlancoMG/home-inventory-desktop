using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Barcodes;

public sealed class LookupBarcodeTests
{
    [Theory]
    [InlineData("", "Barcode.Empty")]
    [InlineData("   ", "Barcode.Empty")]
    [InlineData("12345", "Barcode.InvalidFormat")]
    [InlineData("123456789012345", "Barcode.InvalidFormat")]
    [InlineData("30176204220A3", "Barcode.InvalidFormat")]
    [InlineData("3017-6204", "Barcode.InvalidFormat")]
    public async Task HandleAsync_InvalidCodes_ReturnValidationError(
        string barcode,
        string expected_code)
    {
        var lookup = new RecordingLookup();
        var handler = new LookupBarcodeHandler(lookup);

        var result = await handler.HandleAsync(barcode);

        Assert.True(result.IsFailure);
        Assert.Equal(expected_code, result.Error!.Code);
        Assert.Empty(lookup.Calls);
    }

    [Fact]
    public async Task HandleAsync_TrimsAndDelegatesNormalizedCode()
    {
        var lookup = new RecordingLookup();
        var handler = new LookupBarcodeHandler(lookup);

        var result = await handler.HandleAsync("  3017620422003  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("3017620422003", result.Value!.Barcode);
        Assert.Equal(new[] { "3017620422003" }, lookup.Calls);
    }

    [Fact]
    public async Task HandleAsync_PropagatesLookupFailure()
    {
        var lookup = new RecordingLookup
        {
            Result = Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound)
        };
        var handler = new LookupBarcodeHandler(lookup);

        var result = await handler.HandleAsync("0000000000000");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.NotFound.Code, result.Error!.Code);
    }

    [Fact]
    public async Task HandleAsync_PassesCancellationToken()
    {
        var lookup = new RecordingLookup();
        var handler = new LookupBarcodeHandler(lookup);
        using var source = new CancellationTokenSource();

        await handler.HandleAsync("3017620422003", source.Token);

        Assert.Equal(source.Token, lookup.LastCancellationToken);
    }

    private sealed class RecordingLookup : IBarcodeLookup
    {
        public Result<BarcodeProductDto> Result { get; set; } =
            Result<BarcodeProductDto>.Success(
                new BarcodeProductDto(
                    "3017620422003",
                    "Nutella",
                    "Ferrero",
                    "400 g",
                    null,
                    "Open Food Facts"));

        public List<string> Calls { get; } = new();

        public CancellationToken LastCancellationToken { get; private set; }

        public Task<Result<BarcodeProductDto>> LookupAsync(
            string barcode,
            CancellationToken cancellation_token = default)
        {
            Calls.Add(barcode);
            LastCancellationToken = cancellation_token;
            return Task.FromResult(Result);
        }
    }
}
