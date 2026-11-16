using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HomeInventory.Api;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Services;
using HomeInventory.Infrastructure.Security;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class ApiHostServiceTests
{
    [Fact]
    public async Task StartAsync_ServesHealthAndRequiresAuthentication()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var host = new ApiHostService(context.Database);

        await host.StartAsync(new ApiHostOptions(0, "127.0.0.1"));

        Assert.True(host.IsRunning);
        Assert.NotNull(host.BaseAddress);
        Assert.NotNull(host.Port);
        Assert.True(host.Port > 0);

        using var client = new HttpClient { BaseAddress = new Uri(host.BaseAddress!) };

        var health = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Contains("\"status\":\"ok\"", await health.Content.ReadAsStringAsync());

        var spaces = await client.GetAsync("/api/v1/spaces/tree");
        Assert.Equal(HttpStatusCode.Unauthorized, spaces.StatusCode);

        var open_api = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, open_api.StatusCode);

        await host.StopAsync();
        Assert.False(host.IsRunning);
        Assert.Null(host.BaseAddress);
        Assert.Null(host.Port);
    }

    [Fact]
    public async Task StartAsync_AllowsDesktopAccountToUseTheApi()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(
            context.Database,
            new Pbkdf2PasswordHasher());
        var registration = await session.RegisterAsync("ana", "Ana", "Password1");
        Assert.True(registration.IsSuccess, registration.Error?.Message);

        await using var host = new ApiHostService(context.Database);
        await host.StartAsync(new ApiHostOptions(0, "127.0.0.1"));

        using var client = new HttpClient { BaseAddress = new Uri(host.BaseAddress!) };
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("ana", "Password1"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var auth_session = await login.Content.ReadFromJsonAsync<AuthSessionDto>();
        Assert.NotNull(auth_session);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth_session!.AccessToken);

        var tree = await client.GetAsync("/api/v1/spaces/tree");
        Assert.Equal(HttpStatusCode.OK, tree.StatusCode);
    }

    [Fact]
    public async Task StartAsync_Twice_DoesNotCreateASecondHost()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var host = new ApiHostService(context.Database);

        await host.StartAsync(new ApiHostOptions(0, "127.0.0.1"));
        var first_address = host.BaseAddress;

        await host.StartAsync(new ApiHostOptions(0, "127.0.0.1"));

        Assert.Equal(first_address, host.BaseAddress);
    }
}
