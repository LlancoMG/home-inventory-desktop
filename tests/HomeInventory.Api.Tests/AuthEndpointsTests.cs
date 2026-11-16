using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HomeInventory.Application.Users;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class AuthEndpointsTests
{
    [Fact]
    public async Task Login_ReturnsTokensAndProtectedEndpointAcceptsAccessToken()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var unauthorized = await host.Client.GetAsync("/test/protected");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(
            "application/problem+json",
            unauthorized.Content.Headers.ContentType?.MediaType);

        var login = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("ana", "Password1"));
        Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>();
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(session.RefreshToken));
        Assert.Equal(host.UserId, session.User.Id);
        Assert.Equal(host.HouseholdId, session.User.HouseholdId);

        host.Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var protected_response = await host.Client.GetAsync("/test/protected");
        Assert.Equal(HttpStatusCode.OK, protected_response.StatusCode);
        var body = await protected_response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(host.UserId.ToString(), body.GetProperty("userId").GetString());
    }

    [Fact]
    public async Task Refresh_RotatesTheTokenAndLogoutRevokesIt()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var session = await LoginAsync(host);

        var refresh = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshTokenRequest(session.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshed = await refresh.Content.ReadFromJsonAsync<AuthSessionDto>();
        Assert.NotNull(refreshed);
        Assert.NotEqual(session.RefreshToken, refreshed.RefreshToken);

        var reuse = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshTokenRequest(session.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Contains(
            "\"code\":\"Auth.InvalidRefreshToken\"",
            await reuse.Content.ReadAsStringAsync());

        var logout = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/logout",
            new LogoutRequest(refreshed.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var after_logout = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshTokenRequest(refreshed.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, after_logout.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutToken_ReturnsValidationProblem()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Auth.RefreshTokenRequired\"",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Logout_WithoutToken_IsIdempotent()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/logout",
            new { });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsProblemDetails()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("ana", "WrongPassword1"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"User.InvalidCredentials\"",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AuthEndpoints_AreRateLimited()
    {
        await using var host = await AuthTestHost.CreateAsync();
        HttpResponseMessage? last_response = null;

        for (var attempt = 0; attempt <= ApiAuthentication.auth_permit_limit; attempt++)
        {
            last_response = await host.Client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new LoginRequest("ana", "WrongPassword1"));
        }

        Assert.NotNull(last_response);
        Assert.Equal(HttpStatusCode.TooManyRequests, last_response!.StatusCode);
        Assert.Equal(
            "application/problem+json",
            last_response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Http.429\"",
            await last_response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_DescribesTheLoginAndRefreshResponses()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        foreach (var route in new[] { "/api/v1/auth/login", "/api/v1/auth/refresh" })
        {
            var schema = paths.GetProperty(route)
                .GetProperty("post")
                .GetProperty("responses")
                .GetProperty("200")
                .GetProperty("content")
                .GetProperty("application/json")
                .GetProperty("schema");
            Assert.Contains("AuthSessionDto", schema.GetRawText());
        }

        Assert.Contains(
            "AuthSessionDto",
            document.RootElement.GetProperty("components").GetProperty("schemas").GetRawText());
    }

    private static async Task<AuthSessionDto> LoginAsync(AuthTestHost host)
    {
        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("ana", "Password1"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthSessionDto>())!;
    }
}
