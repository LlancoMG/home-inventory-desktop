using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class LoanNotificationEndpointsTests
{
    [Fact]
    public async Task LoanEndpoints_CreateListFilterAndReturn()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var lot_id = await CreateItemWithLotAsync(host, "Taladro", quantity: 4);
        var contact_id = await CreateContactAsync(host, "María");
        var expected_return_date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(15));

        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/loans",
            new
            {
                lotId = lot_id,
                contactId = contact_id,
                quantity = 2,
                expectedReturnDate = expected_return_date.ToString("yyyy-MM-dd"),
                notes = "  Para el fin de semana  "
            });
        Assert.Equal(HttpStatusCode.Created, create_response.StatusCode);
        var created = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created);

        var list_response = await host.Client.GetAsync("/api/v1/loans");
        Assert.Equal(HttpStatusCode.OK, list_response.StatusCode);
        using (var list = JsonDocument.Parse(await list_response.Content.ReadAsStringAsync()))
        {
            var loan = Assert.Single(list.RootElement.EnumerateArray());
            Assert.Equal(created!.Id, loan.GetProperty("id").GetGuid());
            Assert.Equal("Taladro", loan.GetProperty("itemName").GetString());
            Assert.Equal("María", loan.GetProperty("contactName").GetString());
            Assert.Equal(2, loan.GetProperty("quantity").GetDecimal());
            Assert.Equal("open", loan.GetProperty("status").GetString());
            Assert.False(loan.GetProperty("isOverdue").GetBoolean());
            Assert.Equal("Para el fin de semana", loan.GetProperty("notes").GetString());
        }

        var open_response = await host.Client.GetAsync("/api/v1/loans?status=open");
        Assert.Equal(HttpStatusCode.OK, open_response.StatusCode);
        using (var open = JsonDocument.Parse(await open_response.Content.ReadAsStringAsync()))
        {
            Assert.Single(open.RootElement.EnumerateArray());
        }

        var returned_response = await host.Client.GetAsync("/api/v1/loans?status=returned");
        using (var returned = JsonDocument.Parse(await returned_response.Content.ReadAsStringAsync()))
        {
            Assert.Empty(returned.RootElement.EnumerateArray());
        }

        var invalid_status = await host.Client.GetAsync("/api/v1/loans?status=invalido");
        Assert.Equal(HttpStatusCode.BadRequest, invalid_status.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidLoanStatus\"",
            await invalid_status.Content.ReadAsStringAsync());

        var return_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/loans/{created.Id}/return",
            new { destinationSpaceId = host.SpaceId });
        Assert.Equal(HttpStatusCode.NoContent, return_response.StatusCode);

        var returned_after_response = await host.Client.GetAsync("/api/v1/loans?status=returned");
        using (var returned_after = JsonDocument.Parse(
            await returned_after_response.Content.ReadAsStringAsync()))
        {
            var loan = Assert.Single(returned_after.RootElement.EnumerateArray());
            Assert.Equal(created.Id, loan.GetProperty("id").GetGuid());
            Assert.Equal("returned", loan.GetProperty("status").GetString());
        }

        var return_again = await host.Client.PostAsJsonAsync(
            $"/api/v1/loans/{created.Id}/return",
            new { destinationSpaceId = host.SpaceId });
        Assert.Equal(HttpStatusCode.BadRequest, return_again.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.AlreadyReturned\"",
            await return_again.Content.ReadAsStringAsync());

        var missing_loan = await host.Client.PostAsJsonAsync(
            $"/api/v1/loans/{Guid.NewGuid()}/return",
            new { destinationSpaceId = host.SpaceId });
        Assert.Equal(HttpStatusCode.NotFound, missing_loan.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.NotFound\"",
            await missing_loan.Content.ReadAsStringAsync());

        var missing_space = await host.Client.PostAsJsonAsync(
            $"/api/v1/loans/{Guid.NewGuid()}/return",
            new { destinationSpaceId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, missing_space.StatusCode);

        var null_body = await host.Client.PostAsync(
            $"/api/v1/loans/{Guid.NewGuid()}/return",
            new StringContent("null", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, null_body.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidBody\"",
            await null_body.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LoanEndpoints_CreateWithInvalidData_ReturnStableErrors()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var lot_id = await CreateItemWithLotAsync(host, "Martillo", quantity: 1);
        var contact_id = await CreateContactAsync(host, "Beto");
        var valid_date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)).ToString("yyyy-MM-dd");

        var unknown_lot = await host.Client.PostAsJsonAsync(
            "/api/v1/loans",
            new
            {
                lotId = Guid.NewGuid(),
                contactId = contact_id,
                quantity = 1,
                expectedReturnDate = valid_date
            });
        Assert.Equal(HttpStatusCode.NotFound, unknown_lot.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.LotNotFound\"",
            await unknown_lot.Content.ReadAsStringAsync());

        var unknown_contact = await host.Client.PostAsJsonAsync(
            "/api/v1/loans",
            new
            {
                lotId = lot_id,
                contactId = Guid.NewGuid(),
                quantity = 1,
                expectedReturnDate = valid_date
            });
        Assert.Equal(HttpStatusCode.NotFound, unknown_contact.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.ContactNotFound\"",
            await unknown_contact.Content.ReadAsStringAsync());

        var invalid_quantity = await host.Client.PostAsJsonAsync(
            "/api/v1/loans",
            new
            {
                lotId = lot_id,
                contactId = contact_id,
                quantity = 0,
                expectedReturnDate = valid_date
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalid_quantity.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.InvalidQuantity\"",
            await invalid_quantity.Content.ReadAsStringAsync());

        var invalid_date = await host.Client.PostAsJsonAsync(
            "/api/v1/loans",
            new
            {
                lotId = lot_id,
                contactId = contact_id,
                quantity = 1,
                expectedReturnDate = "2000-01-01"
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalid_date.StatusCode);
        Assert.Contains(
            "\"code\":\"Loan.InvalidExpectedReturnDate\"",
            await invalid_date.Content.ReadAsStringAsync());

        var null_body = await host.Client.PostAsync(
            "/api/v1/loans",
            new StringContent("null", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, null_body.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidBody\"",
            await null_body.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NotificationEndpoints_ListSinceFilterAndMarkAsRead()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var older_created_at = DateTimeOffset.UtcNow.AddHours(-2);
        var newer_created_at = DateTimeOffset.UtcNow.AddMinutes(-5);
        var older = await SeedNotificationAsync(
            host,
            "Aviso viejo",
            older_created_at,
            user_id: null);
        var newer = await SeedNotificationAsync(
            host,
            "Aviso nuevo",
            newer_created_at,
            user_id: host.UserId);

        var list_response = await host.Client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, list_response.StatusCode);
        using (var list = JsonDocument.Parse(await list_response.Content.ReadAsStringAsync()))
        {
            var notifications = list.RootElement.EnumerateArray().ToList();
            Assert.Equal(2, notifications.Count);
            Assert.Equal(newer, notifications[0].GetProperty("id").GetGuid());
            Assert.Equal("info", notifications[0].GetProperty("severity").GetString());
            Assert.False(notifications[0].GetProperty("isRead").GetBoolean());
        }

        var unread_response = await host.Client.GetAsync("/api/v1/notifications?onlyUnread=true");
        using (var unread = JsonDocument.Parse(await unread_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(2, unread.RootElement.GetArrayLength());
        }

        var since = Uri.EscapeDataString(older_created_at.AddMinutes(1).ToString("O"));
        var since_response = await host.Client.GetAsync($"/api/v1/notifications?since={since}");
        Assert.Equal(HttpStatusCode.OK, since_response.StatusCode);
        using (var filtered = JsonDocument.Parse(await since_response.Content.ReadAsStringAsync()))
        {
            var notification = Assert.Single(filtered.RootElement.EnumerateArray());
            Assert.Equal(newer, notification.GetProperty("id").GetGuid());
        }

        var read_response = await host.Client.PostAsync(
            $"/api/v1/notifications/{newer}/read",
            content: null);
        Assert.Equal(HttpStatusCode.OK, read_response.StatusCode);
        using (var read = JsonDocument.Parse(await read_response.Content.ReadAsStringAsync()))
        {
            Assert.True(read.RootElement.GetProperty("isRead").GetBoolean());
            Assert.NotEqual(
                JsonValueKind.Null,
                read.RootElement.GetProperty("readAtUtc").ValueKind);
        }

        var unread_after_response = await host.Client.GetAsync(
            "/api/v1/notifications?onlyUnread=true");
        using (var unread_after = JsonDocument.Parse(
            await unread_after_response.Content.ReadAsStringAsync()))
        {
            var notification = Assert.Single(unread_after.RootElement.EnumerateArray());
            Assert.Equal(older, notification.GetProperty("id").GetGuid());
        }

        var household_read = await host.Client.PostAsync(
            $"/api/v1/notifications/{older}/read",
            content: null);
        Assert.Equal(HttpStatusCode.OK, household_read.StatusCode);

        var missing_read = await host.Client.PostAsync(
            $"/api/v1/notifications/{Guid.NewGuid()}/read",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, missing_read.StatusCode);
        Assert.Contains(
            "\"code\":\"Notification.NotFound\"",
            await missing_read.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LoanAndNotificationEndpoints_WithoutToken_ReturnUnauthorized()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var loans_response = await host.Client.GetAsync("/api/v1/loans");
        var notifications_response = await host.Client.GetAsync("/api/v1/notifications");

        Assert.Equal(HttpStatusCode.Unauthorized, loans_response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, notifications_response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            loans_response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            "application/problem+json",
            notifications_response.Content.Headers.ContentType?.MediaType);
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

    private static async Task<Guid> CreateItemWithLotAsync(
        AuthTestHost host,
        string name,
        decimal quantity)
    {
        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name,
                description = string.Empty,
                unit = "unit",
                minimumStock = 0,
                firstSpaceId = host.SpaceId,
                firstQuantity = quantity
            });
        Assert.Equal(HttpStatusCode.Created, create_response.StatusCode);
        var created = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created);

        var detail_response = await host.Client.GetAsync($"/api/v1/items/{created!.Id}");
        Assert.Equal(HttpStatusCode.OK, detail_response.StatusCode);
        using var detail = JsonDocument.Parse(
            await detail_response.Content.ReadAsStringAsync());
        return detail.RootElement
            .GetProperty("stockLots")
            .EnumerateArray()
            .Single()
            .GetProperty("id")
            .GetGuid();
    }

    private static async Task<Guid> CreateContactAsync(AuthTestHost host, string name)
    {
        using var scope = host.Services.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contact = Contact.Create(host.HouseholdId, name).Value!;
        await db_context.Contacts.AddAsync(contact);
        await db_context.SaveChangesAsync();
        return contact.Id;
    }

    private static async Task<Guid> SeedNotificationAsync(
        AuthTestHost host,
        string title,
        DateTimeOffset created_at,
        Guid? user_id)
    {
        using var scope = host.Services.CreateScope();
        var db_context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notification = Notification.Create(
            host.HouseholdId,
            NotificationType.LowStock,
            NotificationSeverity.Info,
            title,
            $"Mensaje de {title}",
            "Item",
            Guid.NewGuid(),
            $"test:{Guid.NewGuid():N}",
            user_id).Value!;
        db_context.Entry(notification)
            .Property(item => item.CreatedAtUtc)
            .CurrentValue = created_at;
        await db_context.Notifications.AddAsync(notification);
        await db_context.SaveChangesAsync();
        return notification.Id;
    }
}
