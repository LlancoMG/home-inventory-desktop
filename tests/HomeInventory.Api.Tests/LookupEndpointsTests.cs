using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HomeInventory.Application.Users;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class LookupEndpointsTests
{
    [Fact]
    public async Task LookupBarcode_WithKnownCode_ReturnsProduct()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var response = await host.Client.GetAsync(
            $"/api/v1/lookup/barcode/{FakeBarcodeLookup.known_barcode}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(FakeBarcodeLookup.known_barcode, root.GetProperty("barcode").GetString());
        Assert.Equal("Nutella", root.GetProperty("name").GetString());
        Assert.Equal("Ferrero", root.GetProperty("brand").GetString());
        Assert.Equal("400 g", root.GetProperty("quantity").GetString());
        Assert.Equal("Open Food Facts", root.GetProperty("source").GetString());
        Assert.Contains(FakeBarcodeLookup.known_barcode, host.BarcodeLookup.Calls);
    }

    [Fact]
    public async Task LookupBarcode_WithUnknownCode_ReturnsNotFoundProblem()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var response = await host.Client.GetAsync(
            "/api/v1/lookup/barcode/0000000000000");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Barcode.NotFound\"",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LookupBarcode_WhenServiceUnavailable_Returns503Problem()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var response = await host.Client.GetAsync(
            "/api/v1/lookup/barcode/1111111111111");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Barcode.Unavailable\"",
            await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("30176204220A3")]
    [InlineData("3017-6204")]
    public async Task LookupBarcode_WithInvalidCode_Returns400Problem(string code)
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var response = await host.Client.GetAsync($"/api/v1/lookup/barcode/{code}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "\"code\":\"Barcode.InvalidFormat\"",
            await response.Content.ReadAsStringAsync());
        Assert.Empty(host.BarcodeLookup.Calls);
    }

    [Fact]
    public async Task LookupBarcode_WithoutToken_ReturnsUnauthorized()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.GetAsync(
            $"/api/v1/lookup/barcode/{FakeBarcodeLookup.known_barcode}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_IncludesLookupRoute()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/lookup/barcode/{code}", document);
    }

    private static async Task AuthorizeAsync(AuthTestHost host)
    {
        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("ana", "Password1"));
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>();
        Assert.NotNull(session);
        host.Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }
}
