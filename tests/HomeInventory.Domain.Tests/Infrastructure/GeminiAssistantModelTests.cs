using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Gemini;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class GeminiAssistantModelTests
{
    private const string api_key = "test-api-key";
    private const string model_name = "gemini-test";

    [Fact]
    public async Task TranscribeAudioAsync_SendsInlineAudioAndReturnsText()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("guardá leche en la heladera"));
        var model = CreateModel(handler);
        var audio = new AssistantAudioContent([1, 2, 3], "audio/ogg");

        var result = await model.TranscribeAudioAsync(audio);

        Assert.True(result.IsSuccess);
        Assert.Equal("guardá leche en la heladera", result.Value);
        var request = Assert.Single(handler.Requests);
        using var document = JsonDocument.Parse(request.Body!);
        var root = document.RootElement;
        var parts = root.GetProperty("contents")[0].GetProperty("parts");
        var inline = parts[1].GetProperty("inline_data");
        Assert.Equal("audio/ogg", inline.GetProperty("mime_type").GetString());
        Assert.Equal(
            Convert.ToBase64String([1, 2, 3]),
            inline.GetProperty("data").GetString());
        var generation = root.GetProperty("generationConfig");
        Assert.Equal("text/plain", generation.GetProperty("responseMimeType").GetString());
        Assert.False(generation.TryGetProperty("responseSchema", out _));
    }

    [Fact]
    public async Task TranscribeAudioAsync_EmptyAudio_FailsWithoutCallingApi()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.TranscribeAudioAsync(
            new AssistantAudioContent([], "audio/ogg"));

        Assert.True(result.IsFailure);
        Assert.Equal(AssistantModelErrors.AudioEmpty.Code, result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task TranscribeAudioAsync_UnsupportedMimeType_Fails()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.TranscribeAudioAsync(
            new AssistantAudioContent([1], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal(AssistantModelErrors.AudioUnsupported.Code, result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InterpretAsync_TextMessage_SendsClosedSchemaAndMapsIntent()
    {
        const string inner =
            """
            {
              "intent": "find_item",
              "query": "taladro",
              "synonyms": ["taladro eléctrico", "perforadora"]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("¿Dónde está el taladro?");

        Assert.True(result.IsSuccess);
        var interpretation = result.Value!;
        Assert.Equal(AssistantIntent.FindItem, interpretation.Intent);
        Assert.Equal("taladro", interpretation.Query);
        Assert.Equal(["taladro eléctrico", "perforadora"], interpretation.Terms);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Contains(
            "v1beta/models/gemini-test:generateContent",
            request.Uri!.AbsolutePath);
        Assert.DoesNotContain(api_key, request.Uri.ToString());
        Assert.Equal(api_key, request.Headers["x-goog-api-key"]);

        using var document = JsonDocument.Parse(request.Body!);
        var root = document.RootElement;
        var content = root.GetProperty("contents")[0];
        Assert.Equal("user", content.GetProperty("role").GetString());
        Assert.Equal(
            "¿Dónde está el taladro?",
            content.GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Contains(
            "inventario",
            root.GetProperty("systemInstruction")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString()!);
        var generation = root.GetProperty("generationConfig");
        Assert.Equal(
            "application/json",
            generation.GetProperty("responseMimeType").GetString());
        Assert.Equal(
            "OBJECT",
            generation.GetProperty("responseSchema").GetProperty("type").GetString());
        Assert.Equal(0, generation.GetProperty("temperature").GetDouble());
        Assert.Equal(
            2048,
            generation.GetProperty("maxOutputTokens").GetInt32());
    }

    [Fact]
    public async Task InterpretAsync_EmptyQuery_FallsBackToOriginalText()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "find_item", "query": "" }"""));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("  ¿Dónde está el martillo?  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("¿Dónde está el martillo?", result.Value!.Query);
        Assert.Empty(result.Value.Terms);
    }

    [Theory]
    [InlineData("check_stock", AssistantIntent.CheckStock)]
    [InlineData("CheckStock", AssistantIntent.CheckStock)]
    [InlineData("load_from_photo", AssistantIntent.LoadFromPhoto)]
    [InlineData("help", AssistantIntent.Help)]
    [InlineData("cancel", AssistantIntent.Cancel)]
    [InlineData("unknown", AssistantIntent.Unknown)]
    public async Task InterpretAsync_ClosedIntent_IsAccepted(
        string intent_name,
        AssistantIntent expected)
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody($$"""{ "intent": "{{intent_name}}", "query": "leche" }"""));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("¿Cuánta leche queda?");

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value!.Intent);
    }

    [Fact]
    public async Task InterpretAsync_ThoughtParts_AreIgnored()
    {
        const string body =
            """
            {
              "candidates": [
                {
                  "content": {
                    "parts": [
                      { "text": "Razonamiento interno", "thought": true },
                      { "text": "{\"intent\":\"help\",\"query\":\"\"}" }
                    ]
                  },
                  "finishReason": "STOP"
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, body);
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("hola");

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantIntent.Help, result.Value!.Intent);
    }

    [Fact]
    public async Task InterpretAsync_IntentOutsideSchema_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "delete_everything", "query": "todo" }"""));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("borrá todo");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_InvalidJson_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody("no es json"));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("hola");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_MalformedEnvelope_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "no es json");
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("hola");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_EmptyText_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("   ");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.TextEmpty", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InterpretAsync_TextTooLong_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.InterpretAsync(
            new string('a', GeminiAssistantModel.maximum_text_length + 1));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.TextTooLong", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InterpretAsync_PromptBlocked_ReturnsBlocked()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            """{ "promptFeedback": { "blockReason": "SAFETY" }, "candidates": [] }""");
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("contenido bloqueado");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Blocked", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_CandidateSafety_ReturnsBlocked()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "help", "query": "" }""", "SAFETY"));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("hola");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Blocked", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_MaxTokens_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "help", "query": "" }""", "MAX_TOKENS"));
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("hola");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_RateLimitedThenSuccess_RetriesAndHonorsRetryAfter()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.TooManyRequests,
            """{ "error": { "code": 429 } }""",
            TimeSpan.FromSeconds(2));
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "help", "query": "" }"""));
        var delay = new RecordingGeminiDelay();
        var model = CreateModel(handler, delay);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
        var waited = Assert.Single(delay.Delays);
        Assert.Equal(TimeSpan.FromSeconds(2), waited);
    }

    [Fact]
    public async Task InterpretAsync_RateLimitedExhausted_ReturnsRateLimited()
    {
        var handler = new StubHttpMessageHandler();
        for (var index = 0; index < 3; index++)
        {
            handler.EnqueueJson(
                HttpStatusCode.TooManyRequests,
                """{ "error": { "code": 429 } }""");
        }

        var delay = new RecordingGeminiDelay();
        var model = CreateModel(handler, delay);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.RateLimited", result.Error!.Code);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, delay.Delays.Count);
        Assert.All(delay.Delays, value => Assert.True(value > TimeSpan.Zero));
    }

    [Fact]
    public async Task InterpretAsync_ServerErrorExhausted_ReturnsUnavailable()
    {
        var handler = new StubHttpMessageHandler();
        for (var index = 0; index < 3; index++)
        {
            handler.EnqueueJson(
                HttpStatusCode.ServiceUnavailable,
                """{ "error": { "code": 503 } }""");
        }

        var model = CreateModel(handler, new RecordingGeminiDelay());

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Unavailable", result.Error!.Code);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task InterpretAsync_Unauthorized_ReturnsUnauthorizedWithoutRetry()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.Forbidden,
            """{ "error": { "code": 403 } }""");
        var delay = new RecordingGeminiDelay();
        var model = CreateModel(handler, delay);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Unauthorized", result.Error!.Code);
        Assert.Single(handler.Requests);
        Assert.Empty(delay.Delays);
    }

    [Fact]
    public async Task InterpretAsync_InvalidApiKey_ReturnsUnauthorized()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.BadRequest,
            """
            {
              "error": {
                "code": 400,
                "message": "API key not valid. Please pass a valid API key.",
                "status": "INVALID_ARGUMENT"
              }
            }
            """);
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Unauthorized", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_UnknownModel_ReturnsModelNotFound()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.NotFound,
            """{ "error": { "code": 404 } }""");
        var model = CreateModel(handler);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.ModelNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_Timeout_ReturnsTimeout()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueWaitForCancellation();
        var model = CreateModel(
            handler,
            configure: options => options with
            {
                RequestTimeout = TimeSpan.FromMilliseconds(50),
                RetryCount = 0
            });

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Timeout", result.Error!.Code);
    }

    [Fact]
    public async Task InterpretAsync_CallerCancellation_Propagates()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => model.InterpretAsync("ayuda", source.Token));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InterpretAsync_NetworkErrorThenSuccess_Retries()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueException(new HttpRequestException("sin red"));
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "help", "query": "" }"""));
        var delay = new RecordingGeminiDelay();
        var model = CreateModel(handler, delay);

        var result = await model.InterpretAsync("ayuda");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(delay.Delays);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_Jpeg_SendsInlineDataAndParsesItem()
    {
        const string inner =
            """
            {
              "items": [
                {
                  "name": "Leche entera",
                  "category": "Lácteos",
                  "brand": "La Serenísima",
                  "quantity": 1.5,
                  "unit": "litro",
                  "expiryDate": "2026-12-20",
                  "barcode": "779 1234 567890",
                  "attributes": [
                    { "name": "Tipo", "value": "Entera" },
                    { "name": "Envase", "value": "Tetra" }
                  ],
                  "confidence": 0.92
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);
        byte[] bytes = [0xFF, 0xD8, 0xFF, 0xD9];

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent(bytes, "image/jpeg"));

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal("Leche entera", item.Name);
        Assert.Equal("Lácteos", item.CategoryName);
        Assert.Equal("La Serenísima", item.Brand);
        Assert.Equal(1.5m, item.Quantity);
        Assert.Equal("liter", item.Unit);
        Assert.Equal(new DateOnly(2026, 12, 20), item.ExpiryDate);
        Assert.Equal("7791234567890", item.Barcode);
        Assert.Equal(2, item.Attributes!.Count);
        Assert.Equal("Entera", item.Attributes["Tipo"]);
        Assert.Equal(0.92m, item.Confidence);

        using var document = JsonDocument.Parse(handler.Requests[0].Body!);
        var parts = document.RootElement
            .GetProperty("contents")[0]
            .GetProperty("parts");
        Assert.Equal(2, parts.GetArrayLength());
        var inline = parts[1].GetProperty("inline_data");
        Assert.Equal("image/jpeg", inline.GetProperty("mime_type").GetString());
        Assert.Equal(
            Convert.ToBase64String(bytes),
            inline.GetProperty("data").GetString());
        var generation = document.RootElement.GetProperty("generationConfig");
        Assert.Equal(
            8192,
            generation.GetProperty("maxOutputTokens").GetInt32());
        Assert.Equal(0.1, generation.GetProperty("temperature").GetDouble());
    }

    [Fact]
    public async Task AnalyzePhotoAsync_EmptyItems_ReturnsEmptySuccess()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "items": [] }"""));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Items);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_TooManyItems_ReturnsInvalidResponse()
    {
        var items = string.Join(
            ",",
            Enumerable.Range(0, GeminiAssistantModel.maximum_items + 1)
                .Select(index => $$"""{ "name": "Artículo {{index}}", "confidence": 0.5 }"""));
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody($$"""{ "items": [{{items}}] }"""));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_ItemWithoutName_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "items": [ { "confidence": 0.5 } ] }"""));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_SanitizesOptionalFields()
    {
        const string inner =
            """
            {
              "items": [
                {
                  "name": "  Detergente  ",
                  "quantity": -1,
                  "unit": "docena",
                  "expiryDate": "20/12/2026",
                  "barcode": "abc",
                  "confidence": 92
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        var item = Assert.Single(result.Value!.Items);
        Assert.Equal("Detergente", item.Name);
        Assert.Null(item.Quantity);
        Assert.Null(item.Unit);
        Assert.Null(item.ExpiryDate);
        Assert.Null(item.Barcode);
        Assert.Null(item.Attributes);
        Assert.Equal(0.92m, item.Confidence);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_Box_IsParsedAndInvalidBoxesIgnored()
    {
        const string inner =
            """
            {
              "items": [
                { "name": "Leche", "confidence": 0.9, "box_2d": [100, 200.4, 600, 1200] },
                { "name": "Yogur", "confidence": 0.9, "box_2d": [500, 500, 505, 900] },
                { "name": "Queso", "confidence": 0.9, "box_2d": [1, 2, 3] },
                { "name": "Pan", "confidence": 0.9, "box_2d": "arriba" },
                { "name": "Arroz", "confidence": 0.9, "box_2d": [0.1, 0.25, 0.5, 0.75] },
                { "name": "Café", "confidence": 0.9, "box": [10, 20, 300, 400] }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        Assert.True(result.IsSuccess);
        var items = result.Value!.Items;
        Assert.Equal(new AssistantBoundingBox(100, 200, 600, 1000), items[0].Box);
        Assert.Null(items[1].Box);
        Assert.Null(items[2].Box);
        Assert.Null(items[3].Box);
        Assert.Equal(new AssistantBoundingBox(100, 250, 500, 750), items[4].Box);
        Assert.Equal(new AssistantBoundingBox(10, 20, 300, 400), items[5].Box);
        using var document = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var schema = document.RootElement.GetProperty("generationConfig").GetProperty("responseSchema");
        Assert.True(schema.GetProperty("properties").GetProperty("items").GetProperty("items")
            .GetProperty("properties").TryGetProperty("box_2d", out _));
        Assert.Contains(
            "box_2d",
            schema.GetProperty("properties").GetProperty("items").GetProperty("items")
                .GetProperty("required").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task AnalyzePhotoAsync_IsoDateTime_IsAcceptedAsDate()
    {
        const string inner =
            """
            {
              "items": [
                {
                  "name": "Yogur",
                  "expiryDate": "2026-12-20T00:00:00Z",
                  "confidence": 0.8
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "image/jpeg"));

        var item = Assert.Single(result.Value!.Items);
        Assert.Equal(new DateOnly(2026, 12, 20), item.ExpiryDate);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_EmptyPhoto_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoEmpty", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_TooLarge_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);
        var bytes = new byte[GeminiAssistantModel.maximum_photo_bytes + 1];

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent(bytes, "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoTooLarge", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AnalyzePhotoAsync_UnsupportedMimeType_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.AnalyzePhotoAsync(
            new AssistantPhotoContent([1, 2, 3], "application/pdf"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoUnsupported", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SuggestMealsAsync_SendsOnlyFoodDataAndReturnsSuggestions()
    {
        const string inner =
            """
            {
              "suggestions": [
                {
                  "name": "Tortilla de papa",
                  "description": "Cociná la papa y mezclá con huevo.",
                  "uses": ["papa", "huevo"],
                  "optionalExtras": ["cebolla"]
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.SuggestMealsAsync([
            new AssistantFoodItem("Papa", 1m, HomeInventory.Domain.Items.UnitOfMeasure.Kilogram, new DateOnly(2026, 12, 10)),
            new AssistantFoodItem("Huevo", 6m, HomeInventory.Domain.Items.UnitOfMeasure.Unit, null)
        ]);

        Assert.True(result.IsSuccess);
        var suggestion = Assert.Single(result.Value!.Suggestions);
        Assert.Equal("Tortilla de papa", suggestion.Name);
        Assert.Equal(["papa", "huevo"], suggestion.Uses);
        Assert.Equal(["cebolla"], suggestion.OptionalExtras);

        var request = Assert.Single(handler.Requests);
        using var document = JsonDocument.Parse(request.Body!);
        var root = document.RootElement;
        Assert.Contains(
            "cocina",
            root.GetProperty("systemInstruction")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString()!);
        var prompt = root.GetProperty("contents")[0]
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString()!;
        Assert.Contains("Papa", prompt);
        Assert.Contains("2026-12-10", prompt);
        Assert.DoesNotContain("Casa ›", prompt);
        var generation = root.GetProperty("generationConfig");
        Assert.Equal(
            "OBJECT",
            generation.GetProperty("responseSchema").GetProperty("type").GetString());
        Assert.Equal(0.7, generation.GetProperty("temperature").GetDouble());
        Assert.Equal(
            4096,
            generation.GetProperty("maxOutputTokens").GetInt32());
    }

    [Fact]
    public async Task SuggestMealsAsync_WithPriority_SendsTodayDaysLeftAndPriorityNote()
    {
        const string inner = """{ "suggestions": [ { "name": "Flan", "description": "Mezclá y horneá.", "uses": ["leche"] } ] }""";
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody(inner));
        var model = CreateModel(handler);

        var result = await model.SuggestMealsAsync(
            [new AssistantFoodItem("Leche", 1m, HomeInventory.Domain.Items.UnitOfMeasure.Liter, new DateOnly(2026, 12, 11))],
            new AssistantMealOptions(new DateOnly(2026, 12, 9), PrioritizeExpiring: true));

        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var prompt = document.RootElement.GetProperty("contents")[0]
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString()!;
        Assert.Contains("Hoy es 2026-12-09.", prompt);
        Assert.Contains("PRIORIZAR", prompt);
        Assert.Contains("\"diasParaVencer\":2", prompt);
    }

    [Fact]
    public async Task SuggestMealsAsync_EmptyItems_ReturnsErrorWithoutRequest()
    {
        var handler = new StubHttpMessageHandler();
        var model = CreateModel(handler);

        var result = await model.SuggestMealsAsync([]);

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.MealItemsEmpty", result.Error!.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SuggestMealsAsync_InvalidJson_ReturnsInvalidResponse()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, SuccessBody("no es json"));
        var model = CreateModel(handler);

        var result = await model.SuggestMealsAsync([
            new AssistantFoodItem("Arroz", 1m, HomeInventory.Domain.Items.UnitOfMeasure.Kilogram, null)
        ]);

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.InvalidResponse", result.Error!.Code);
    }

    [Fact]
    public void Constructor_InvalidOptions_Throw()
    {
        using var client = new HttpClient();

        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(client, ValidOptions() with { ApiKey = " " }));
        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(client, ValidOptions() with { Model = "../otro" }));
        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(
                client,
                ValidOptions() with { RequestTimeout = TimeSpan.Zero }));
        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(
                client,
                ValidOptions() with { MaximumConcurrentCalls = 0 }));
        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(client, ValidOptions() with { RetryCount = -1 }));
        Assert.Throws<ArgumentException>(
            () => new GeminiAssistantModel(
                client,
                ValidOptions() with { InitialRetryDelay = TimeSpan.FromSeconds(-1) }));
    }

    [Fact]
    public async Task InterpretAsync_ConcurrencyLimit_BlocksSecondCall()
    {
        var gate = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubHttpMessageHandler(gate);
        handler.EnqueueJson(
            HttpStatusCode.OK,
            SuccessBody("""{ "intent": "help", "query": "" }"""));
        var model = CreateModel(
            handler,
            configure: options => options with { MaximumConcurrentCalls = 1 });

        var first = model.InterpretAsync("uno");
        await handler.Started.Task;
        using var source = new CancellationTokenSource();
        var second = model.InterpretAsync("dos", source.Token);
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Single(handler.Requests);

        gate.SetResult(null);
        Assert.True((await first).IsSuccess);
    }

    private static GeminiAssistantModelOptions ValidOptions() =>
        new()
        {
            ApiKey = api_key,
            Model = model_name,
            RequestTimeout = TimeSpan.FromSeconds(5),
            RetryCount = 2,
            InitialRetryDelay = TimeSpan.FromMilliseconds(1)
        };

    private static GeminiAssistantModel CreateModel(
        StubHttpMessageHandler handler,
        RecordingGeminiDelay? delay = null,
        Func<GeminiAssistantModelOptions, GeminiAssistantModelOptions>? configure = null)
    {
        var options = ValidOptions();
        if (configure is not null)
        {
            options = configure(options);
        }

        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(GeminiAssistantModel.base_address)
        };
        return new GeminiAssistantModel(
            client,
            options,
            delay ?? new RecordingGeminiDelay());
    }

    private static string SuccessBody(
        string text,
        string finish_reason = "STOP") =>
        $$"""
        {
          "candidates": [
            {
              "content": {
                "role": "model",
                "parts": [ { "text": {{JsonSerializer.Serialize(text)}} } ]
              },
              "finishReason": "{{finish_reason}}"
            }
          ]
        }
        """;

    private sealed record RecordedRequest(
        HttpMethod Method,
        Uri? Uri,
        IReadOnlyDictionary<string, string> Headers,
        string? Body);

    private sealed class RecordingGeminiDelay : IGeminiDelay
    {
        public List<TimeSpan> Delays { get; } = [];

        public Task WaitAsync(
            TimeSpan duration,
            CancellationToken cancellation_token)
        {
            cancellation_token.ThrowIfCancellationRequested();
            Delays.Add(duration);
            return Task.CompletedTask;
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>
            _responses = new();
        private readonly TaskCompletionSource<object?>? _gate;

        public StubHttpMessageHandler(TaskCompletionSource<object?>? gate = null)
        {
            _gate = gate;
        }

        public List<RecordedRequest> Requests { get; } = [];

        public TaskCompletionSource<object?> Started { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public void EnqueueJson(
            HttpStatusCode status_code,
            string body,
            TimeSpan? retry_after = null) =>
            _responses.Enqueue((_, _) =>
            {
                var response = new HttpResponseMessage(status_code)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                if (retry_after is { } delay)
                {
                    response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
                }

                return Task.FromResult(response);
            });

        public void EnqueueException(Exception exception) =>
            _responses.Enqueue((_, _) => Task.FromException<HttpResponseMessage>(exception));

        public void EnqueueWaitForCancellation() =>
            _responses.Enqueue(async (_, cancellation_token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellation_token);
                throw new InvalidOperationException("La espera debía cancelarse.");
            });

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri,
                request.Headers.ToDictionary(
                    header => header.Key,
                    header => string.Join(",", header.Value),
                    StringComparer.OrdinalIgnoreCase),
                request.Content is null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken)));

            Started.TrySetResult(null);
            if (_gate is not null)
            {
                await _gate.Task.WaitAsync(cancellationToken);
            }

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No hay una respuesta preparada.");
            }

            return await _responses.Dequeue()(request, cancellationToken);
        }
    }
}
