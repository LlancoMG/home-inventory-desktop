using System.Net;
using System.Text;
using HomeInventory.Application.Barcodes;
using HomeInventory.Infrastructure.Barcodes;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class OpenFoodFactsBarcodeLookupTests
{
    [Fact]
    public async Task LookupAsync_FoundProduct_MapsFields()
    {
        const string body = """
            {
              "status": 1,
              "product": {
                "code": "3017620422003",
                "product_name": "  Nutella  ",
                "brands": "Nutella, Ferrero",
                "quantity": " 400 g ",
                "image_front_small_url": "https://images.example/nutella.jpg",
                "image_url": "https://images.example/nutella-large.jpg"
              }
            }
            """;
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, body));
        var lookup = CreateLookup(handler);

        var result = await lookup.LookupAsync("3017620422003");

        Assert.True(result.IsSuccess);
        var product = result.Value!;
        Assert.Equal("3017620422003", product.Barcode);
        Assert.Equal("Nutella", product.Name);
        Assert.Equal("Nutella", product.Brand);
        Assert.Equal("400 g", product.Quantity);
        Assert.Equal("https://images.example/nutella.jpg", product.ImageUrl);
        Assert.Equal(OpenFoodFactsBarcodeLookup.source, product.Source);
        Assert.Contains("3017620422003", handler.LastRequest!.RequestUri!.ToString());
        Assert.Contains("fields=", handler.LastRequest.RequestUri.Query);
    }

    [Fact]
    public async Task LookupAsync_UsesImageUrlWhenFrontImageMissing()
    {
        const string body = """
            {
              "status": 1,
              "product": {
                "product_name": "Leche",
                "brands": "",
                "image_url": "https://images.example/leche.jpg"
              }
            }
            """;
        var lookup = CreateLookup(
            new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, body)));

        var result = await lookup.LookupAsync("8410000000000");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.Brand);
        Assert.Null(result.Value.Quantity);
        Assert.Equal("https://images.example/leche.jpg", result.Value.ImageUrl);
    }

    [Fact]
    public async Task LookupAsync_IgnoresNonHttpImage()
    {
        const string body = """
            {
              "status": 1,
              "product": {
                "product_name": "Leche",
                "image_front_small_url": "data:image/png;base64,AAAA"
              }
            }
            """;
        var lookup = CreateLookup(
            new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, body)));

        var result = await lookup.LookupAsync("8410000000000");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.ImageUrl);
    }

    [Theory]
    [InlineData(0, "0", null)]
    [InlineData(1, "0", null)]
    [InlineData(1, "1", "")]
    public async Task LookupAsync_UnknownOrUnnamedProduct_ReturnsNotFound(
        int status,
        string product_present,
        string? name)
    {
        var product = product_present == "1"
            ? $$"""{"product_name": "{{name}}"}"""
            : "null";
        var body = $$"""
            {
              "status": {{status}},
              "product": {{product}}
            }
            """;
        var lookup = CreateLookup(
            new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, body)));

        var result = await lookup.LookupAsync("0000000000000");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.NotFound.Code, result.Error!.Code);
    }

    [Fact]
    public async Task LookupAsync_HttpNotFound_ReturnsNotFound()
    {
        var lookup = CreateLookup(
            new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.NotFound, "{}")));

        var result = await lookup.LookupAsync("0000000000000");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.NotFound.Code, result.Error!.Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task LookupAsync_ServerError_ReturnsUnavailable(HttpStatusCode status_code)
    {
        var lookup = CreateLookup(
            new StubHttpMessageHandler(_ => JsonResponse(status_code, "{}")));

        var result = await lookup.LookupAsync("3017620422003");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.Unavailable.Code, result.Error!.Code);
    }

    [Fact]
    public async Task LookupAsync_InvalidJson_ReturnsUnavailable()
    {
        var lookup = CreateLookup(
            new StubHttpMessageHandler(
                _ => JsonResponse(HttpStatusCode.OK, "no es json")));

        var result = await lookup.LookupAsync("3017620422003");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.Unavailable.Code, result.Error!.Code);
    }

    [Fact]
    public async Task LookupAsync_NetworkFailure_ReturnsUnavailable()
    {
        var lookup = CreateLookup(
            new StubHttpMessageHandler(
                _ => throw new HttpRequestException("sin red")));

        var result = await lookup.LookupAsync("3017620422003");

        Assert.True(result.IsFailure);
        Assert.Equal(BarcodeErrors.Unavailable.Code, result.Error!.Code);
    }

    [Fact]
    public async Task LookupAsync_Cancelled_PropagatesCancellation()
    {
        var lookup = CreateLookup(
            new StubHttpMessageHandler(
                _ => throw new OperationCanceledException()));
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => lookup.LookupAsync("3017620422003", source.Token));
    }

    private static OpenFoodFactsBarcodeLookup CreateLookup(
        StubHttpMessageHandler handler)
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(OpenFoodFactsBarcodeLookup.base_address)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            OpenFoodFactsBarcodeLookup.user_agent);
        return new OpenFoodFactsBarcodeLookup(client);
    }

    private static HttpResponseMessage JsonResponse(
        HttpStatusCode status_code,
        string body) =>
        new(status_code)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_handler(request));
        }
    }
}
