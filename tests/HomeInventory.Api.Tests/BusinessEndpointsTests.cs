using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HomeInventory.Application.Users;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class BusinessEndpointsTests
{
    [Fact]
    public async Task BusinessEndpoints_WithoutToken_ReturnUnauthorizedProblemDetails()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.GetAsync("/api/v1/spaces/tree");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Http.401\"",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SpaceEndpoints_CreateReadUpdateMoveAndDelete()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var room = await CreateSpaceAsync(host, "room", "Cocina", host.SpaceId);
        var garage = await CreateSpaceAsync(host, "room", "Garaje", host.SpaceId);
        var furniture = await CreateSpaceAsync(host, "furniture", "Alacena", room);

        var tree_response = await host.Client.GetAsync("/api/v1/spaces/tree");
        Assert.Equal(HttpStatusCode.OK, tree_response.StatusCode);
        using (var tree = JsonDocument.Parse(await tree_response.Content.ReadAsStringAsync()))
        {
            var root = tree.RootElement
                .EnumerateArray()
                .Single(element => element.GetProperty("id").GetGuid() == host.SpaceId);
            var children = root.GetProperty("children")
                .EnumerateArray()
                .Select(element => element.GetProperty("id").GetGuid())
                .ToList();
            Assert.Contains(room, children);
            Assert.Contains(garage, children);
        }

        var contents_response = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        Assert.Equal(HttpStatusCode.OK, contents_response.StatusCode);
        using (var contents = JsonDocument.Parse(await contents_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(
                "Cocina",
                contents.RootElement.GetProperty("space").GetProperty("name").GetString());
            Assert.Equal(
                furniture,
                contents.RootElement.GetProperty("childSpaces").EnumerateArray().Single().GetProperty("id").GetGuid());
        }

        var update_response = await host.Client.PutAsJsonAsync(
            $"/api/v1/spaces/{room}",
            new
            {
                name = "Cocina renovada",
                description = "Actualizada"
            });
        Assert.Equal(HttpStatusCode.NoContent, update_response.StatusCode);

        var updated_response = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        using (var updated = JsonDocument.Parse(await updated_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(
                "Cocina renovada",
                updated.RootElement.GetProperty("space").GetProperty("name").GetString());
        }

        var move_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/spaces/{furniture}/move",
            new { newParentId = garage });
        Assert.Equal(HttpStatusCode.NoContent, move_response.StatusCode);

        var garage_response = await host.Client.GetAsync($"/api/v1/spaces/{garage}");
        using (var garage_contents = JsonDocument.Parse(await garage_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(
                furniture,
                garage_contents.RootElement.GetProperty("childSpaces").EnumerateArray().Single().GetProperty("id").GetGuid());
        }

        var invalid_move = await host.Client.PostAsJsonAsync(
            $"/api/v1/spaces/{garage}/move",
            new { newParentId = (Guid?)null });
        Assert.Equal(HttpStatusCode.BadRequest, invalid_move.StatusCode);
        Assert.Contains(
            "\"code\":\"Space.InvalidParent\"",
            await invalid_move.Content.ReadAsStringAsync());

        var delete_response = await host.Client.DeleteAsync($"/api/v1/spaces/{room}");
        Assert.Equal(HttpStatusCode.NoContent, delete_response.StatusCode);

        var missing_response = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        Assert.Equal(HttpStatusCode.NotFound, missing_response.StatusCode);
    }

    [Fact]
    public async Task ItemEndpoints_CreateSearchUpdateStockAndDelete()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var pantry = await CreateSpaceAsync(host, "room", "Despensa", host.SpaceId);

        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name = "Arroz Integral",
                description = "Grano largo",
                unit = "kilogram",
                minimumStock = 2,
                firstSpaceId = host.SpaceId,
                firstQuantity = 5
            });
        Assert.Equal(HttpStatusCode.Created, create_response.StatusCode);
        var created_item = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created_item);

        var detail_response = await host.Client.GetAsync($"/api/v1/items/{created_item!.Id}");
        Assert.Equal(HttpStatusCode.OK, detail_response.StatusCode);
        Guid lot_id;
        using (var detail = JsonDocument.Parse(await detail_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(
                "Arroz Integral",
                detail.RootElement.GetProperty("item").GetProperty("name").GetString());
            Assert.Equal(1, detail.RootElement.GetProperty("stockLots").GetArrayLength());
            lot_id = detail.RootElement.GetProperty("stockLots").EnumerateArray().Single().GetProperty("id").GetGuid();
        }

        var search_response = await host.Client.GetAsync("/api/v1/items?search=arroz");
        Assert.Equal(HttpStatusCode.OK, search_response.StatusCode);
        using (var search = JsonDocument.Parse(await search_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, search.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(
                created_item.Id,
                search.RootElement.GetProperty("results").EnumerateArray().Single().GetProperty("itemId").GetGuid());
        }

        var update_response = await host.Client.PutAsJsonAsync(
            $"/api/v1/items/{created_item.Id}",
            new
            {
                name = "Arroz Largo",
                description = "Grano largo actualizado",
                unit = "kilogram",
                minimumStock = 3,
                tags = new[] { "cocina", "grano" },
                notes = "Revisar stock"
            });
        Assert.Equal(HttpStatusCode.NoContent, update_response.StatusCode);

        var updated_search = await host.Client.GetAsync("/api/v1/items?search=largo");
        using (var search = JsonDocument.Parse(await updated_search.Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, search.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(
                "Arroz Largo",
                search.RootElement.GetProperty("results").EnumerateArray().Single().GetProperty("name").GetString());
        }

        var add_stock_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/items/{created_item.Id}/stock",
            new
            {
                spaceId = host.SpaceId,
                quantity = 2,
                notes = "Reposición"
            });
        Assert.Equal(HttpStatusCode.Created, add_stock_response.StatusCode);

        var movements_response = await host.Client.GetAsync(
            $"/api/v1/items/{created_item.Id}/movements");
        Assert.Equal(HttpStatusCode.OK, movements_response.StatusCode);
        using (var movements = JsonDocument.Parse(await movements_response.Content.ReadAsStringAsync()))
        {
            Assert.True(movements.RootElement.GetProperty("movements").GetArrayLength() >= 1);
        }

        var adjust_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/adjust",
            new { newQuantity = 6, reason = "Conteo" });
        Assert.Equal(HttpStatusCode.NoContent, adjust_response.StatusCode);

        var transfer_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/transfer",
            new { destinationSpaceId = pantry, quantity = 2 });
        Assert.Equal(HttpStatusCode.NoContent, transfer_response.StatusCode);

        var remove_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/remove",
            new { quantity = 1, reason = "Consumo" });
        Assert.Equal(HttpStatusCode.NoContent, remove_response.StatusCode);

        var detail_after_response = await host.Client.GetAsync($"/api/v1/items/{created_item.Id}");
        using (var detail_after = JsonDocument.Parse(await detail_after_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(2, detail_after.RootElement.GetProperty("stockLots").GetArrayLength());
        }

        var delete_with_stock = await host.Client.DeleteAsync($"/api/v1/items/{created_item.Id}");
        Assert.Equal(HttpStatusCode.BadRequest, delete_with_stock.StatusCode);
        Assert.Contains(
            "\"code\":\"Item.HasContent\"",
            await delete_with_stock.Content.ReadAsStringAsync());

        var empty_item_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name = "Artículo sin stock",
                description = string.Empty,
                unit = "unit",
                minimumStock = 0,
                firstSpaceId = host.SpaceId,
                firstQuantity = 0
            });
        var empty_item = await empty_item_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(empty_item);

        var delete_empty = await host.Client.DeleteAsync($"/api/v1/items/{empty_item!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete_empty.StatusCode);
    }

    [Fact]
    public async Task SpaceEndpoints_LayoutRootTreeAndCascadeDelete()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var room = await CreateSpaceAsync(host, "room", "Estudio", host.SpaceId);
        var furniture = await CreateSpaceAsync(host, "furniture", "Escritorio", room);

        var layout_response = await host.Client.GetAsync("/api/v1/spaces/layout");
        Assert.Equal(HttpStatusCode.OK, layout_response.StatusCode);
        using (var layout = JsonDocument.Parse(await layout_response.Content.ReadAsStringAsync()))
        {
            Assert.Contains(
                layout.RootElement.EnumerateArray(),
                element => element.GetProperty("id").GetGuid() == furniture);
        }

        var root_tree_response = await host.Client.GetAsync(
            $"/api/v1/spaces/tree?rootSpaceId={room}");
        Assert.Equal(HttpStatusCode.OK, root_tree_response.StatusCode);
        using (var root_tree = JsonDocument.Parse(await root_tree_response.Content.ReadAsStringAsync()))
        {
            var root = Assert.Single(root_tree.RootElement.EnumerateArray());
            Assert.Equal(room, root.GetProperty("id").GetGuid());
            Assert.Equal(
                furniture,
                root.GetProperty("children").EnumerateArray().Single().GetProperty("id").GetGuid());
        }

        var delete_response = await host.Client.DeleteAsync(
            $"/api/v1/spaces/{room}?cascade=true");
        Assert.Equal(HttpStatusCode.NoContent, delete_response.StatusCode);

        var deleted_furniture = await host.Client.GetAsync($"/api/v1/spaces/{furniture}");
        Assert.Equal(HttpStatusCode.NotFound, deleted_furniture.StatusCode);
    }

    [Fact]
    public async Task ItemEndpoints_MoveMissingResourcesAndStockErrors()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var source = await CreateSpaceAsync(host, "room", "Origen", host.SpaceId);
        var destination = await CreateSpaceAsync(host, "room", "Destino", host.SpaceId);

        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name = "Taladro",
                description = string.Empty,
                unit = "unit",
                minimumStock = 5,
                firstSpaceId = source,
                firstQuantity = 3
            });
        var created_item = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created_item);

        var move_response = await host.Client.PostAsJsonAsync(
            $"/api/v1/items/{created_item!.Id}/move",
            new { destinationSpaceId = destination });
        Assert.Equal(HttpStatusCode.NoContent, move_response.StatusCode);

        var detail_response = await host.Client.GetAsync($"/api/v1/items/{created_item.Id}");
        var detail_json = await detail_response.Content.ReadAsStringAsync();
        using (var detail = JsonDocument.Parse(detail_json))
        {
            var lots = detail.RootElement.GetProperty("stockLots").EnumerateArray().ToList();
            Assert.Contains(
                lots,
                lot => lot.GetProperty("spaceId").GetGuid() == destination &&
                       lot.GetProperty("quantity").GetDecimal() == 3);
        }

        var search_response = await host.Client.GetAsync(
            $"/api/v1/items?search=taladro&categoryId={host.CategoryId}&spaceId={destination}&status=lowStock");
        Assert.True(
            search_response.StatusCode == HttpStatusCode.OK,
            await search_response.Content.ReadAsStringAsync());
        using (var search = JsonDocument.Parse(await search_response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, search.RootElement.GetProperty("totalCount").GetInt32());
        }

        var missing_item = await host.Client.GetAsync($"/api/v1/items/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing_item.StatusCode);

        var missing_movements = await host.Client.GetAsync(
            $"/api/v1/items/{Guid.NewGuid()}/movements");
        Assert.Equal(HttpStatusCode.NotFound, missing_movements.StatusCode);

        var missing_update = await host.Client.PutAsJsonAsync(
            $"/api/v1/items/{Guid.NewGuid()}",
            new { name = "X", description = string.Empty, unit = "unit", minimumStock = 0 });
        Assert.Equal(HttpStatusCode.NotFound, missing_update.StatusCode);

        var missing_delete = await host.Client.DeleteAsync($"/api/v1/items/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing_delete.StatusCode);

        var missing_move = await host.Client.PostAsJsonAsync(
            $"/api/v1/items/{Guid.NewGuid()}/move",
            new { destinationSpaceId = destination });
        Assert.Equal(HttpStatusCode.NotFound, missing_move.StatusCode);

        using var active_lot_document = JsonDocument.Parse(detail_json);
        var lot_id = active_lot_document.RootElement
            .GetProperty("stockLots")
            .EnumerateArray()
            .Single(lot => lot.GetProperty("quantity").GetDecimal() > 0)
            .GetProperty("id")
            .GetGuid();

        var invalid_transfer = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/transfer",
            new { destinationSpaceId = destination, quantity = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid_transfer.StatusCode);
        Assert.Contains(
            "\"code\":\"Stock.InvalidDestination\"",
            await invalid_transfer.Content.ReadAsStringAsync());

        var negative_adjust = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/adjust",
            new { newQuantity = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, negative_adjust.StatusCode);
        Assert.Contains(
            "\"code\":\"Stock.InvalidQuantity\"",
            await negative_adjust.Content.ReadAsStringAsync());

        var too_much_remove = await host.Client.PostAsJsonAsync(
            $"/api/v1/stock-lots/{lot_id}/remove",
            new { quantity = 99 });
        Assert.Equal(HttpStatusCode.BadRequest, too_much_remove.StatusCode);
        Assert.Contains(
            "\"code\":\"Stock.InsufficientQuantity\"",
            await too_much_remove.Content.ReadAsStringAsync());

        var invalid_stock_space = await host.Client.PostAsJsonAsync(
            $"/api/v1/items/{created_item.Id}/stock",
            new { spaceId = Guid.NewGuid(), quantity = 1 });
        Assert.Equal(HttpStatusCode.NotFound, invalid_stock_space.StatusCode);
        Assert.Contains(
            "\"code\":\"Stock.SpaceNotFound\"",
            await invalid_stock_space.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CategoryEndpoints_ListCreateAndRejectDuplicates()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var list_response = await host.Client.GetAsync("/api/v1/categories");
        Assert.Equal(HttpStatusCode.OK, list_response.StatusCode);
        using (var list = JsonDocument.Parse(await list_response.Content.ReadAsStringAsync()))
        {
            Assert.Contains(
                list.RootElement.EnumerateArray(),
                category => category.GetProperty("name").GetString() == "General");
        }

        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/categories",
            new
            {
                name = "Herramientas",
                icon = "tool",
                color = "#FF0000",
                expiryAlertDays = 30
            });
        Assert.Equal(HttpStatusCode.Created, create_response.StatusCode);
        var created = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created);

        var duplicate_response = await host.Client.PostAsJsonAsync(
            "/api/v1/categories",
            new { name = "Herramientas" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Category.NameAlreadyExists\"",
            await duplicate_response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BusinessEndpoints_WithForeignHouseholdToken_ReturnForbidden()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var foreign_token = host.CreateAccessToken(Guid.NewGuid(), host.UserId);
        host.Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", foreign_token);

        var response = await host.Client.GetAsync("/api/v1/spaces/tree");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "\"code\":\"Http.403\"",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BusinessEndpoints_ValidationErrors_UseProblemDetails()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var space_response = await host.Client.PostAsJsonAsync(
            "/api/v1/spaces",
            new { type = "room", name = string.Empty });
        Assert.Equal(HttpStatusCode.BadRequest, space_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Space.NameRequired\"",
            await space_response.Content.ReadAsStringAsync());

        var item_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = Guid.NewGuid(),
                name = "Huérfano",
                description = string.Empty,
                unit = "unit",
                minimumStock = 0,
                firstSpaceId = host.SpaceId,
                firstQuantity = 1
            });
        Assert.Equal(HttpStatusCode.NotFound, item_response.StatusCode);
        Assert.Contains(
            "\"code\":\"Item.CategoryNotFound\"",
            await item_response.Content.ReadAsStringAsync());

        var empty_search = await host.Client.GetAsync("/api/v1/items?search=");
        Assert.Equal(HttpStatusCode.BadRequest, empty_search.StatusCode);
        Assert.Contains(
            "\"code\":\"Search.EmptySearchText\"",
            await empty_search.Content.ReadAsStringAsync());

        var invalid_limit = await host.Client.GetAsync("/api/v1/items?search=arroz&limit=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid_limit.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidLimit\"",
            await invalid_limit.Content.ReadAsStringAsync());

        var invalid_status = await host.Client.GetAsync(
            "/api/v1/items?search=arroz&status=invalido");
        Assert.Equal(HttpStatusCode.BadRequest, invalid_status.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidStatus\"",
            await invalid_status.Content.ReadAsStringAsync());

        var null_body = await host.Client.PostAsync(
            "/api/v1/spaces",
            new StringContent("null", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, null_body.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidBody\"",
            await null_body.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SpaceEndpoints_EtagAndIfMatch_DetectStaleVersions()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var room = await CreateSpaceAsync(host, "room", "Cocina", host.SpaceId);

        var detail = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var original_etag = detail.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(original_etag));

        using var update_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/spaces/{room}")
        {
            Content = JsonContent.Create(new { name = "Cocina renovada" })
        };
        update_request.Headers.TryAddWithoutValidation("If-Match", original_etag);
        var update = await host.Client.SendAsync(update_request);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        var updated_etag = update.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(updated_etag));
        Assert.NotEqual(original_etag, updated_etag);

        using var stale_update_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/spaces/{room}")
        {
            Content = JsonContent.Create(new { name = "Cocina vieja" })
        };
        stale_update_request.Headers.TryAddWithoutValidation("If-Match", original_etag);
        var stale_update = await host.Client.SendAsync(stale_update_request);
        Assert.Equal(HttpStatusCode.Conflict, stale_update.StatusCode);
        Assert.Contains(
            "\"code\":\"Concurrency.VersionMismatch\"",
            await stale_update.Content.ReadAsStringAsync());

        var current = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        Assert.Equal(updated_etag, current.Headers.ETag?.Tag);

        using var stale_delete_request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/spaces/{room}");
        stale_delete_request.Headers.TryAddWithoutValidation("If-Match", original_etag);
        var stale_delete = await host.Client.SendAsync(stale_delete_request);
        Assert.Equal(HttpStatusCode.Conflict, stale_delete.StatusCode);

        using var delete_request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/spaces/{room}");
        delete_request.Headers.TryAddWithoutValidation("If-Match", updated_etag);
        var delete = await host.Client.SendAsync(delete_request);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task ItemEndpoints_EtagAndIfMatch_DetectStaleVersions()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var create_response = await host.Client.PostAsJsonAsync(
            "/api/v1/items",
            new
            {
                categoryId = host.CategoryId,
                name = "Arroz",
                description = string.Empty,
                unit = "kilogram",
                minimumStock = 0,
                firstSpaceId = host.SpaceId,
                firstQuantity = 0
            });
        var created_item = await create_response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created_item);

        var detail = await host.Client.GetAsync($"/api/v1/items/{created_item!.Id}");
        var original_etag = detail.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(original_etag));

        using var update_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/items/{created_item.Id}")
        {
            Content = JsonContent.Create(new
            {
                name = "Arroz Integral",
                description = string.Empty,
                unit = "kilogram",
                minimumStock = 1
            })
        };
        update_request.Headers.TryAddWithoutValidation("If-Match", $"W/{original_etag}");
        var update = await host.Client.SendAsync(update_request);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        var updated_etag = update.Headers.ETag?.Tag;
        Assert.False(string.IsNullOrWhiteSpace(updated_etag));
        Assert.NotEqual(original_etag, updated_etag);

        using var stale_update_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/items/{created_item.Id}")
        {
            Content = JsonContent.Create(new
            {
                name = "Arroz viejo",
                description = string.Empty,
                unit = "kilogram",
                minimumStock = 1
            })
        };
        stale_update_request.Headers.TryAddWithoutValidation("If-Match", original_etag);
        var stale_update = await host.Client.SendAsync(stale_update_request);
        Assert.Equal(HttpStatusCode.Conflict, stale_update.StatusCode);
        Assert.Contains(
            "\"code\":\"Concurrency.VersionMismatch\"",
            await stale_update.Content.ReadAsStringAsync());

        using var stale_delete_request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/items/{created_item.Id}");
        stale_delete_request.Headers.TryAddWithoutValidation("If-Match", original_etag);
        var stale_delete = await host.Client.SendAsync(stale_delete_request);
        Assert.Equal(HttpStatusCode.Conflict, stale_delete.StatusCode);

        using var delete_request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/items/{created_item.Id}");
        delete_request.Headers.TryAddWithoutValidation("If-Match", updated_etag);
        var delete = await host.Client.SendAsync(delete_request);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task WriteEndpoints_InvalidIfMatch_ReturnValidationProblem()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await AuthorizeAsync(host);

        var room = await CreateSpaceAsync(host, "room", "Cocina", host.SpaceId);

        using var invalid_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/spaces/{room}")
        {
            Content = JsonContent.Create(new { name = "Cocina" })
        };
        invalid_request.Headers.TryAddWithoutValidation("If-Match", "abc");
        var invalid = await host.Client.SendAsync(invalid_request);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains(
            "\"code\":\"Api.InvalidIfMatch\"",
            await invalid.Content.ReadAsStringAsync());

        using var wildcard_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/spaces/{room}")
        {
            Content = JsonContent.Create(new { name = "Cocina renovada" })
        };
        wildcard_request.Headers.TryAddWithoutValidation("If-Match", "*");
        var wildcard = await host.Client.SendAsync(wildcard_request);
        Assert.Equal(HttpStatusCode.NoContent, wildcard.StatusCode);

        var current = await host.Client.GetAsync($"/api/v1/spaces/{room}");
        var unquoted_etag = current.Headers.ETag!.Tag.Trim('"');
        using var unquoted_request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/spaces/{room}")
        {
            Content = JsonContent.Create(new { name = "Cocina final" })
        };
        unquoted_request.Headers.TryAddWithoutValidation("If-Match", unquoted_etag);
        var unquoted = await host.Client.SendAsync(unquoted_request);
        Assert.Equal(HttpStatusCode.NoContent, unquoted.StatusCode);
    }

    [Fact]
    public async Task OpenApi_WithAuthentication_IncludesBusinessRoutes()
    {
        await using var host = await AuthTestHost.CreateAsync();

        var response = await host.Client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/spaces/tree", document);
        Assert.Contains("/api/v1/items", document);
        Assert.Contains("/api/v1/stock-lots/{id}/transfer", document);
        Assert.Contains("/api/v1/categories", document);
        Assert.Contains("/api/v1/attachments", document);
        Assert.Contains("/api/v1/attachments/{id}/thumbnail", document);
        Assert.Contains("/api/v1/loans", document);
        Assert.Contains("/api/v1/notifications", document);
        Assert.DoesNotContain("\"/api/v1/spaces/\"", document);
        Assert.DoesNotContain("\"/api/v1/items/\"", document);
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

    private static async Task<Guid> CreateSpaceAsync(
        AuthTestHost host,
        string type,
        string name,
        Guid parent_id)
    {
        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/spaces",
            new
            {
                type,
                name,
                parentId = parent_id
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CreatedResponse>();
        Assert.NotNull(created);
        return created!.Id;
    }
}
