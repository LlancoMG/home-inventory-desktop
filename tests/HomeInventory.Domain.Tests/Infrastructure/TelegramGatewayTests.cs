using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Telegram;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class TelegramGatewayTests
{
    private const string token = "123456:TEST-TOKEN";
    private static readonly TimeSpan poll_timeout = TimeSpan.FromSeconds(25);

    [Fact]
    public async Task GetUpdatesAsync_TextMessage_MapsMessage()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 10,
                  "message": {
                    "message_id": 1,
                    "from": { "id": 200, "is_bot": false, "first_name": "Ana", "username": "ana" },
                    "chat": { "id": 100, "type": "private" },
                    "date": 1,
                    "text": "¿Dónde está el taladro?"
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsSuccess);
        var message = Assert.Single(result.Value!);
        Assert.Equal(10, message.UpdateId);
        Assert.Equal(100, message.ChatId);
        Assert.Equal(200, message.UserId);
        Assert.Equal("@ana", message.UserName);
        Assert.Equal("¿Dónde está el taladro?", message.Text);
        Assert.Null(message.Photo);
        Assert.False(message.HasCallback);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Contains("getUpdates", request.Uri!.AbsolutePath);
        Assert.Contains("offset=0", request.Uri.Query);
        Assert.Contains("timeout=25", request.Uri.Query);
        Assert.Contains("allowed_updates", request.Uri.Query);
    }

    [Fact]
    public async Task GetUpdatesAsync_Photo_SelectsLargestSize()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 11,
                  "message": {
                    "message_id": 2,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "date": 1,
                    "photo": [
                      { "file_id": "small", "file_unique_id": "s", "width": 90, "height": 90, "file_size": 900 },
                      { "file_id": "large", "file_unique_id": "l", "width": 800, "height": 600, "file_size": 50000 }
                    ]
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.True(message.HasPhoto);
        Assert.Equal("large", message.Photo!.FileId);
        Assert.Equal("l", message.Photo.FileUniqueId);
        Assert.Equal(50000, message.Photo.FileSizeBytes);
        Assert.Equal("image/jpeg", message.Photo.MimeType);
        Assert.Equal(800, message.Photo.Width);
        Assert.Equal(600, message.Photo.Height);
    }

    [Fact]
    public async Task GetUpdatesAsync_ImageDocument_MapsAsPhoto()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 12,
                  "message": {
                    "message_id": 3,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "date": 1,
                    "document": {
                      "file_id": "doc-1",
                      "file_unique_id": "d1",
                      "file_name": "etiqueta.jpg",
                      "mime_type": "image/jpeg",
                      "file_size": 4000
                    }
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.Equal("doc-1", message.Photo!.FileId);
        Assert.Equal("image/jpeg", message.Photo.MimeType);
        Assert.Equal(4000, message.Photo.FileSizeBytes);
        Assert.Equal(0, message.Photo.Width);
        Assert.Equal(0, message.Photo.Height);
    }

    [Fact]
    public async Task GetUpdatesAsync_NonImageDocument_IsIgnoredButAdvancesOffset()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 13,
                  "message": {
                    "message_id": 4,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "date": 1,
                    "document": {
                      "file_id": "doc-2",
                      "mime_type": "application/pdf",
                      "file_size": 9000
                    }
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var store = new InMemoryTelegramUpdateStore();
        var gateway = CreateGateway(handler, store);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
        Assert.Equal(13, await store.GetLastUpdateIdAsync());
    }

    [Fact]
    public async Task GetUpdatesAsync_CallbackQuery_MapsDataAndQueryId()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 14,
                  "callback_query": {
                    "id": "cb-1",
                    "from": { "id": 200, "username": "ana" },
                    "message": { "message_id": 5, "chat": { "id": 100 } },
                    "data": "confirm:opaque-token"
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.Equal(100, message.ChatId);
        Assert.Equal(200, message.UserId);
        Assert.Equal("@ana", message.UserName);
        Assert.Equal("confirm:opaque-token", message.CallbackData);
        Assert.Equal("cb-1", message.CallbackQueryId);
        Assert.True(message.HasCallback);
    }

    [Fact]
    public async Task GetUpdatesAsync_DuplicateWithinBatch_IsReturnedOnce()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 15,
                  "message": {
                    "message_id": 6,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "text": "primero"
                  }
                },
                {
                  "update_id": 15,
                  "message": {
                    "message_id": 7,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "text": "duplicado"
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.Equal("primero", message.Text);
    }

    [Fact]
    public async Task GetUpdatesAsync_AlreadyProcessedUpdate_IsSkippedAcrossPolls()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 16,
                  "message": {
                    "message_id": 8,
                    "from": { "id": 200, "first_name": "Ana" },
                    "chat": { "id": 100 },
                    "text": "hola"
                  }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var first = await gateway.GetUpdatesAsync(poll_timeout);
        var second = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.Single(first.Value!);
        Assert.Empty(second.Value!);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("offset=17", handler.Requests[1].Uri!.Query);
    }

    [Fact]
    public async Task GetUpdatesAsync_UnsupportedUpdate_AdvancesOffset()
    {
        const string body = """
            {
              "ok": true,
              "result": [
                {
                  "update_id": 20,
                  "edited_message": { "message_id": 1, "chat": { "id": 100 } }
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var store = new InMemoryTelegramUpdateStore();
        var gateway = CreateGateway(handler, store);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
        Assert.Equal(20, await store.GetLastUpdateIdAsync());
    }

    [Fact]
    public async Task GetUpdatesAsync_RateLimited_ReturnsRateLimited()
    {
        const string body = """
            { "ok": false, "error_code": 429, "description": "Too Many Requests" }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.TooManyRequests, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.RateLimited", result.Error!.Code);
    }

    [Fact]
    public async Task GetUpdatesAsync_Conflict_ReturnsConflict()
    {
        const string body = """
            { "ok": false, "error_code": 409, "description": "Conflict: terminated by other getUpdates request" }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Conflict, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.Conflict", result.Error!.Code);
    }

    [Fact]
    public async Task GetUpdatesAsync_Unauthorized_ReturnsUnauthorized()
    {
        const string body = """
            { "ok": false, "error_code": 401, "description": "Unauthorized" }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Unauthorized, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.Unauthorized", result.Error!.Code);
    }

    [Fact]
    public async Task GetUpdatesAsync_InvalidJson_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "no es json");
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task GetUpdatesAsync_NetworkError_ReturnsUnavailable()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueException(new HttpRequestException("sin red"));
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.Unavailable", result.Error!.Code);
    }

    [Fact]
    public async Task GetUpdatesAsync_TimeoutAboveMaximum_ClampsToFiftySeconds()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "ok": true, "result": [] }""");
        var gateway = CreateGateway(handler);

        await gateway.GetUpdatesAsync(TimeSpan.FromMinutes(5));

        Assert.Contains("timeout=50", handler.Requests[0].Uri!.Query);
    }

    [Fact]
    public async Task SendMessageAsync_WithButtons_PostsInlineKeyboard()
    {
        const string body = """{ "ok": true, "result": { "message_id": 9 } }""";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);
        var reply = new AssistantReply("Elegí el destino")
        {
            Buttons =
            [
                new AssistantButton("Heladera", "destination:1"),
                new AssistantButton("Alacena", "destination:2")
            ]
        };

        var result = await gateway.SendMessageAsync(100, reply);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Contains("sendMessage", request.Uri!.AbsolutePath);
        using var document = JsonDocument.Parse(request.Body!);
        var root = document.RootElement;
        Assert.Equal(100, root.GetProperty("chat_id").GetInt64());
        Assert.Equal("Elegí el destino", root.GetProperty("text").GetString());
        var keyboard = root.GetProperty("reply_markup").GetProperty("inline_keyboard");
        Assert.Equal(2, keyboard.GetArrayLength());
        Assert.Equal(
            "destination:1",
            keyboard[0][0].GetProperty("callback_data").GetString());
    }

    [Fact]
    public async Task SendMessageAsync_TooLong_ReturnsErrorWithoutSending()
    {
        var handler = new StubHttpMessageHandler();
        var gateway = CreateGateway(handler);

        var result = await gateway.SendMessageAsync(
            100,
            new AssistantReply(new string('a', TelegramGateway.maximum_message_length + 1)));

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.MessageTooLong", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendMessageAsync_CallbackDataTooLong_ReturnsErrorWithoutSending()
    {
        var handler = new StubHttpMessageHandler();
        var gateway = CreateGateway(handler);
        var reply = new AssistantReply("Elegí")
        {
            Buttons = [new AssistantButton("Otro", new string('x', 65))]
        };

        var result = await gateway.SendMessageAsync(100, reply);

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.CallbackDataTooLong", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendMessageAsync_EmptyText_ReturnsErrorWithoutSending()
    {
        var handler = new StubHttpMessageHandler();
        var gateway = CreateGateway(handler);

        var result = await gateway.SendMessageAsync(100, new AssistantReply("   "));

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.MessageEmpty", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendMessageAsync_Rejected_ReturnsRejected()
    {
        const string body = """
            { "ok": false, "error_code": 400, "description": "Bad Request: chat not found" }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.BadRequest, body);
        handler.EnqueueJson(HttpStatusCode.BadRequest, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.SendMessageAsync(100, new AssistantReply("Hola"));

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.Rejected", result.Error!.Code);
        // El rechazo se reintenta una vez como texto plano antes de rendirse.
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task SendMessageAsync_SendsHtmlParseMode()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "ok": true, "result": { "message_id": 9 } }""");
        var gateway = CreateGateway(handler);

        var result = await gateway.SendMessageAsync(100, new AssistantReply("✅ <b>Listo</b>"));

        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal("HTML", document.RootElement.GetProperty("parse_mode").GetString());
        Assert.Equal("✅ <b>Listo</b>", document.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendMessageAsync_HtmlRejected_RetriesOnceAsPlainText()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.BadRequest,
            """{ "ok": false, "error_code": 400, "description": "Bad Request: can't parse entities" }""");
        handler.EnqueueJson(HttpStatusCode.OK, """{ "ok": true, "result": { "message_id": 9 } }""");
        var gateway = CreateGateway(handler);

        var result = await gateway.SendMessageAsync(
            100,
            new AssistantReply("📍 <b>Casa &gt; Cocina</b> &amp; más"));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
        using var retry = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.False(retry.RootElement.TryGetProperty("parse_mode", out _));
        Assert.Equal("📍 Casa > Cocina & más", retry.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendMessageAsync_ActionButtonsShareRowsAndOptionsGetOwnRow()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "ok": true, "result": { "message_id": 9 } }""");
        var gateway = CreateGateway(handler);
        var reply = new AssistantReply("Elegí")
        {
            Buttons =
            [
                AssistantText.Option("📍 Heladera", "d:1"),
                AssistantText.Option("📍 Alacena", "d:2"),
                AssistantText.Action("A", "a:1"),
                AssistantText.Action("B", "a:2"),
                AssistantText.Action("C", "a:3"),
                AssistantText.Action("D", "a:4")
            ]
        };

        var result = await gateway.SendMessageAsync(100, reply);

        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var keyboard = document.RootElement.GetProperty("reply_markup").GetProperty("inline_keyboard");
        Assert.Equal(4, keyboard.GetArrayLength());
        Assert.Equal(1, keyboard[0].GetArrayLength());
        Assert.Equal(1, keyboard[1].GetArrayLength());
        Assert.Equal(TelegramGateway.maximum_actions_per_row, keyboard[2].GetArrayLength());
        Assert.Equal(1, keyboard[3].GetArrayLength());
    }

    [Fact]
    public async Task AnswerCallbackQueryAsync_PostsCallbackQueryId()
    {
        const string body = """{ "ok": true, "result": true }""";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.AnswerCallbackQueryAsync("cb-1", "Listo");

        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal(
            "cb-1",
            document.RootElement.GetProperty("callback_query_id").GetString());
        Assert.Equal("Listo", document.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task DeleteWebhookAsync_CallsDeleteWebhook()
    {
        const string body = """{ "ok": true, "result": true }""";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.DeleteWebhookAsync();

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Contains("deleteWebhook", request.Uri!.AbsolutePath);
        Assert.Contains("drop_pending_updates=false", request.Uri.Query);
    }

    [Fact]
    public async Task DownloadPhotoAsync_ReturnsBytesAndContentType()
    {
        const string metadata = """
            {
              "ok": true,
              "result": {
                "file_id": "file-1",
                "file_unique_id": "u1",
                "file_size": 4,
                "file_path": "photos/file_1.jpg"
              }
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        handler.EnqueueBytes(
            HttpStatusCode.OK,
            [0xFF, 0xD8, 0xFF, 0xD9],
            "image/jpeg");
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadPhotoAsync("file-1");

        Assert.True(result.IsSuccess);
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xD9], result.Value!.JpegBytes);
        Assert.Equal("image/jpeg", result.Value.MimeType);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("getFile", handler.Requests[0].Uri!.AbsolutePath);
        Assert.Contains("file_id=file-1", handler.Requests[0].Uri!.Query);
        Assert.Contains("photos/file_1.jpg", handler.Requests[1].Uri!.AbsolutePath);
    }

    [Fact]
    public async Task DownloadPhotoAsync_MetadataTooLarge_ReturnsFileTooLarge()
    {
        const string metadata = """
            {
              "ok": true,
              "result": {
                "file_id": "file-2",
                "file_size": 20971521,
                "file_path": "photos/file_2.jpg"
              }
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadPhotoAsync("file-2");

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.FileTooLarge", result.Error!.Code);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task DownloadPhotoAsync_FileUnavailable_ReturnsFileNotFound()
    {
        const string metadata = """
            {
              "ok": true,
              "result": {
                "file_id": "file-3",
                "file_size": 4,
                "file_path": "photos/file_3.jpg"
              }
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        handler.EnqueueBytes(HttpStatusCode.NotFound, [], "text/plain");
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadPhotoAsync("file-3");

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.FileNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task DownloadPhotoAsync_InvalidFilePath_ReturnsInvalidResponse()
    {
        const string metadata = """
            {
              "ok": true,
              "result": {
                "file_id": "file-4",
                "file_size": 4,
                "file_path": "../secret.txt"
              }
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadPhotoAsync("file-4");

        Assert.True(result.IsFailure);
        Assert.Equal("Telegram.InvalidResponse", result.Error!.Code);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task DownloadPhotoAsync_OctetStreamContentType_InfersImageFromPath()
    {
        // El servidor de archivos de Telegram responde application/octet-stream;
        // el tipo real se deduce de la extensión para no rechazar la foto.
        const string metadata = """
            {"ok":true,"result":{"file_id":"f","file_size":4,"file_path":"photos/file_9.jpg"}}
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        handler.EnqueueBytes(HttpStatusCode.OK, [0xFF, 0xD8, 0xFF, 0xD9], "application/octet-stream");
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadPhotoAsync("f");

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value!.MimeType);
    }

    [Theory]
    [InlineData("voice/file_1.oga", "audio/ogg")]
    [InlineData("voice/file_1.ogg", "audio/ogg")]
    [InlineData("music/file_2.mp3", "audio/mpeg")]
    [InlineData("music/file_3.m4a", "audio/mp4")]
    [InlineData("documents/file_4.wav", "audio/wav")]
    [InlineData("voice/file_5", "audio/ogg")]
    public async Task DownloadVoiceAsync_OctetStreamContentType_InfersAudioFromPath(
        string file_path,
        string expected_mime_type)
    {
        var metadata =
            "{\"ok\":true,\"result\":{\"file_id\":\"v\",\"file_size\":3,\"file_path\":\"" +
            file_path + "\"}}";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, metadata);
        handler.EnqueueBytes(HttpStatusCode.OK, [1, 2, 3], "application/octet-stream");
        var gateway = CreateGateway(handler);

        var result = await gateway.DownloadVoiceAsync("v");

        Assert.True(result.IsSuccess);
        Assert.Equal(expected_mime_type, result.Value!.MimeType);
    }

    [Fact]
    public async Task GetUpdatesAsync_AudioFile_MapsAsVoice()
    {
        const string body = """
            {"ok":true,"result":[{"update_id":30,"message":{"message_id":3,
              "from":{"id":200,"first_name":"Ana"},"chat":{"id":100},"date":1,
              "audio":{"file_id":"aud","file_unique_id":"a","duration":12,"mime_type":"audio/mpeg","file_size":900}}}]}
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.True(message.HasVoice);
        Assert.Equal("aud", message.Voice!.FileId);
        Assert.Equal(12, message.Voice.DurationSeconds);
        Assert.Equal("audio/mpeg", message.Voice.MimeType);
    }

    [Fact]
    public async Task GetUpdatesAsync_AudioDocument_MapsAsVoice()
    {
        const string body = """
            {"ok":true,"result":[{"update_id":31,"message":{"message_id":4,
              "from":{"id":200,"first_name":"Ana"},"chat":{"id":100},"date":1,
              "document":{"file_id":"doc","file_unique_id":"d","file_name":"nota.ogg","mime_type":"audio/ogg","file_size":900}}}]}
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var gateway = CreateGateway(handler);

        var result = await gateway.GetUpdatesAsync(poll_timeout);

        var message = Assert.Single(result.Value!);
        Assert.True(message.HasVoice);
        Assert.False(message.HasPhoto);
        Assert.Equal("doc", message.Voice!.FileId);
    }

    [Fact]
    public void Constructor_WithoutToken_Throws()
    {
        using var client = new HttpClient();

        Assert.Throws<ArgumentException>(() => new TelegramGateway(client, "   "));
    }

    [Fact]
    public async Task DeleteWebhookAsync_WithoutClientBaseAddress_UsesTelegramHost()
    {
        const string body = """{"ok":true,"result":true}""";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        using var client = new HttpClient(handler);
        var gateway = new TelegramGateway(client, token);

        var result = await gateway.DeleteWebhookAsync();

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("api.telegram.org", request.Uri!.Host);
        Assert.Contains("deleteWebhook", request.Uri.AbsolutePath);
        Assert.Contains("bot" + token, request.Uri.AbsolutePath);
    }

    private static TelegramGateway CreateGateway(
        StubHttpMessageHandler handler,
        ITelegramUpdateStore? store = null)
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(TelegramGateway.base_address)
        };
        return new TelegramGateway(
            client,
            token,
            store ?? new InMemoryTelegramUpdateStore());
    }

    private sealed record RecordedRequest(
        HttpMethod Method,
        Uri? Uri,
        string? Body);

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, Task<HttpResponseMessage>>> _responses = new();

        public List<RecordedRequest> Requests { get; } = [];

        public void EnqueueJson(HttpStatusCode status_code, string body) =>
            _responses.Enqueue(_ => Task.FromResult(new HttpResponseMessage(status_code)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            }));

        public void EnqueueBytes(
            HttpStatusCode status_code,
            byte[] bytes,
            string content_type)
        {
            _responses.Enqueue(_ =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue(content_type);
                return Task.FromResult(new HttpResponseMessage(status_code)
                {
                    Content = content
                });
            });
        }

        public void EnqueueException(Exception exception) =>
            _responses.Enqueue(_ => Task.FromException<HttpResponseMessage>(exception));

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri,
                request.Content is null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken)));

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No hay una respuesta preparada.");
            }

            return await _responses.Dequeue()(request);
        }
    }
}
