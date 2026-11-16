using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HomeInventory.Application.Users;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class PhotoEndpointsTests
{
    private static readonly byte[] one_pixel_png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task PhotoEndpoints_UploadDownloadAndThumbnail()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);
        var item_id = await CreateItemAsync(host);

        using var item_form = CreateForm("item", item_id, one_pixel_png, is_primary: "true");
        var upload_response = await host.Client.PostAsync("/api/v1/attachments", item_form);
        Assert.Equal(HttpStatusCode.Created, upload_response.StatusCode);

        using var uploaded = JsonDocument.Parse(
            await upload_response.Content.ReadAsStringAsync());
        var attachment_id = uploaded.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("item", uploaded.RootElement.GetProperty("ownerType").GetString());
        Assert.Equal(item_id, uploaded.RootElement.GetProperty("ownerId").GetGuid());
        Assert.Equal("image/jpeg", uploaded.RootElement.GetProperty("contentType").GetString());
        Assert.True(uploaded.RootElement.GetProperty("isPrimary").GetBoolean());
        Assert.True(uploaded.RootElement.GetProperty("sizeBytes").GetInt64() > 0);
        Assert.False(uploaded.RootElement.TryGetProperty("storagePath", out _));

        var download_response = await host.Client.GetAsync(
            $"/api/v1/attachments/{attachment_id}");
        Assert.Equal(HttpStatusCode.OK, download_response.StatusCode);
        Assert.Equal(
            "image/jpeg",
            download_response.Content.Headers.ContentType?.MediaType);
        var full_bytes = await download_response.Content.ReadAsByteArrayAsync();
        Assert.True(full_bytes.Length > 2);
        Assert.Equal(0xFF, full_bytes[0]);
        Assert.Equal(0xD8, full_bytes[1]);

        var thumbnail_response = await host.Client.GetAsync(
            $"/api/v1/attachments/{attachment_id}/thumbnail");
        Assert.Equal(HttpStatusCode.OK, thumbnail_response.StatusCode);
        Assert.Equal(
            "image/jpeg",
            thumbnail_response.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await thumbnail_response.Content.ReadAsByteArrayAsync());

        using var space_form = CreateForm("space", host.SpaceId, one_pixel_png);
        var space_response = await host.Client.PostAsync("/api/v1/attachments", space_form);
        Assert.Equal(HttpStatusCode.Created, space_response.StatusCode);
        using var space_uploaded = JsonDocument.Parse(
            await space_response.Content.ReadAsStringAsync());
        Assert.Equal("space", space_uploaded.RootElement.GetProperty("ownerType").GetString());
        Assert.True(space_uploaded.RootElement.GetProperty("isPrimary").GetBoolean());
    }

    [Fact]
    public async Task PhotoEndpoints_InvalidRequests_UseProblemDetails()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);
        var item_id = await CreateItemAsync(host);

        using var without_file = CreateForm("item", item_id);
        var missing_file = await host.Client.PostAsync("/api/v1/attachments", without_file);
        Assert.Equal(HttpStatusCode.BadRequest, missing_file.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.MissingFile\"",
            await missing_file.Content.ReadAsStringAsync());

        using var invalid_owner_type = CreateForm("unknown", item_id, one_pixel_png);
        var invalid_type = await host.Client.PostAsync("/api/v1/attachments", invalid_owner_type);
        Assert.Equal(HttpStatusCode.BadRequest, invalid_type.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidOwnerType\"",
            await invalid_type.Content.ReadAsStringAsync());

        using var invalid_owner_id = CreateForm("item", Guid.Empty, one_pixel_png);
        var invalid_id = await host.Client.PostAsync("/api/v1/attachments", invalid_owner_id);
        Assert.Equal(HttpStatusCode.BadRequest, invalid_id.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidOwnerId\"",
            await invalid_id.Content.ReadAsStringAsync());

        using var invalid_primary = CreateForm(
            "item",
            item_id,
            one_pixel_png,
            is_primary: "quizas");
        var invalid_primary_response = await host.Client.PostAsync(
            "/api/v1/attachments",
            invalid_primary);
        Assert.Equal(HttpStatusCode.BadRequest, invalid_primary_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidBody\"",
            await invalid_primary_response.Content.ReadAsStringAsync());

        using var invalid_content_type = CreateForm(
            "item",
            item_id,
            one_pixel_png,
            content_type: "text/plain");
        var invalid_content = await host.Client.PostAsync(
            "/api/v1/attachments",
            invalid_content_type);
        Assert.Equal(HttpStatusCode.BadRequest, invalid_content.StatusCode);
        Assert.Contains(
            "\"code\":\"Attachment.InvalidContentType\"",
            await invalid_content.Content.ReadAsStringAsync());

        using var invalid_image = CreateForm(
            "item",
            item_id,
            Encoding.UTF8.GetBytes("no es una imagen"));
        var invalid_image_response = await host.Client.PostAsync(
            "/api/v1/attachments",
            invalid_image);
        Assert.Equal(HttpStatusCode.BadRequest, invalid_image_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Attachment.InvalidContentType\"",
            await invalid_image_response.Content.ReadAsStringAsync());

        using var missing_owner = CreateForm("item", Guid.NewGuid(), one_pixel_png);
        var owner_not_found = await host.Client.PostAsync("/api/v1/attachments", missing_owner);
        Assert.Equal(HttpStatusCode.NotFound, owner_not_found.StatusCode);
        Assert.Contains(
            "\"code\":\"Attachment.OwnerNotFound\"",
            await owner_not_found.Content.ReadAsStringAsync());

        var not_form = await host.Client.PostAsync(
            "/api/v1/attachments",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, not_form.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidBody\"",
            await not_form.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PhotoEndpoints_MissingAttachment_ReturnNotFound()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);
        var attachment_id = Guid.NewGuid();

        var full_response = await host.Client.GetAsync(
            $"/api/v1/attachments/{attachment_id}");
        Assert.Equal(HttpStatusCode.NotFound, full_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Attachment.NotFound\"",
            await full_response.Content.ReadAsStringAsync());

        var thumbnail_response = await host.Client.GetAsync(
            $"/api/v1/attachments/{attachment_id}/thumbnail");
        Assert.Equal(HttpStatusCode.NotFound, thumbnail_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Attachment.NotFound\"",
            await thumbnail_response.Content.ReadAsStringAsync());
    }

    private static MultipartFormDataContent CreateForm(
        string owner_type,
        Guid owner_id,
        byte[]? image = null,
        string content_type = "image/png",
        string? is_primary = null)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(owner_type), "ownerType");
        form.Add(new StringContent(owner_id.ToString()), "ownerId");

        if (is_primary is not null)
        {
            form.Add(new StringContent(is_primary), "isPrimary");
        }

        if (image is not null)
        {
            var file_content = new ByteArrayContent(image);
            file_content.Headers.ContentType = new MediaTypeHeaderValue(content_type);
            form.Add(file_content, "file", "foto.png");
        }

        return form;
    }

    private static async Task<Guid> CreateItemAsync(AuthTestHost host)
    {
        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name = "Cámara",
                description = "Artículo para probar fotos",
                unit = "unit",
                minimumStock = 0,
                firstSpaceId = host.SpaceId,
                firstQuantity = 1
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created);
        return created!.Id;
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
