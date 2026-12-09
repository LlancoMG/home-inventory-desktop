using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Telegram;

/// <summary>
/// Cliente de la Bot API de Telegram por HTTPS. No usa webhooks: cada consulta
/// es un long polling saliente con <c>getUpdates</c>. El token se recibe al
/// construir el gateway y no aparece en mensajes de error ni en registros.
/// </summary>
public sealed class TelegramGateway : ITelegramGateway
{
    public const string base_address = "https://api.telegram.org/";
    public const int maximum_photo_bytes = 20 * 1024 * 1024;
    public const int maximum_voice_bytes = 20 * 1024 * 1024;
    public const int maximum_message_length = 4096;
    public const int maximum_callback_data_bytes = 64;
    public const int maximum_buttons = 100;

    private const int polling_limit = 100;
    public const int maximum_actions_per_row = 3;
    private const string html_parse_mode = "HTML";
    private const string image_mime_type = "image/jpeg";
    private const string voice_mime_type = "audio/ogg";
    private const string allowed_updates = "[\"message\",\"callback_query\"]";

    private static readonly JsonSerializerOptions json_options =
        new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http_client;
    private readonly string _token;
    private readonly ITelegramUpdateStore _update_store;

    public TelegramGateway(
        HttpClient http_client,
        string token,
        ITelegramUpdateStore? update_store = null)
    {
        _http_client = http_client ?? throw new ArgumentNullException(nameof(http_client));
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("El token del bot es obligatorio.", nameof(token));
        }

        _token = token.Trim();
        _update_store = update_store ?? new InMemoryTelegramUpdateStore();
    }

    public async Task<Result> DeleteWebhookAsync(
        CancellationToken cancellation_token = default)
    {
        var path = $"bot{_token}/deleteWebhook?drop_pending_updates=false";
        var response = await SendRequestAsync(
            HttpMethod.Get,
            path,
            content: null,
            cancellation_token);
        return ParseBooleanResponse(response);
    }

    public async Task<Result<IReadOnlyList<AssistantInboundMessage>>> GetUpdatesAsync(
        TimeSpan timeout,
        CancellationToken cancellation_token = default)
    {
        var last_update_id = await _update_store.GetLastUpdateIdAsync(cancellation_token);
        var offset = last_update_id is null ? 0 : last_update_id.Value + 1;
        var timeout_seconds = (int)Math.Clamp(timeout.TotalSeconds, 0, 50);
        var allowed = Uri.EscapeDataString(allowed_updates);

        var path =
            $"bot{_token}/getUpdates" +
            $"?offset={offset}" +
            $"&limit={polling_limit}" +
            $"&timeout={timeout_seconds}" +
            $"&allowed_updates={allowed}";

        var response = await SendRequestAsync(
            HttpMethod.Get,
            path,
            content: null,
            cancellation_token);
        if (response.IsFailure)
        {
            return Result<IReadOnlyList<AssistantInboundMessage>>.Failure(response.Error!);
        }

        var payload = Deserialize<TelegramUpdatesResponse>(response.Value!);
        if (payload is null)
        {
            return Result<IReadOnlyList<AssistantInboundMessage>>.Failure(
                TelegramErrors.InvalidResponse);
        }

        if (!payload.Ok)
        {
            return Result<IReadOnlyList<AssistantInboundMessage>>.Failure(
                MapError(HttpStatusCode.OK, response.Value!));
        }

        if (payload.Result is null)
        {
            return Result<IReadOnlyList<AssistantInboundMessage>>.Failure(
                TelegramErrors.InvalidResponse);
        }

        var messages = new List<AssistantInboundMessage>();
        var highest_update_id = last_update_id ?? -1;
        foreach (var update in payload.Result)
        {
            // Telegram garantiza orden creciente. Comparar contra el último
            // aceptado deduplica tanto el mismo lote como un reintento.
            if (update.UpdateId <= highest_update_id)
            {
                continue;
            }

            highest_update_id = update.UpdateId;
            var message = MapUpdate(update);
            if (message is not null)
            {
                messages.Add(message);
            }
        }

        if (highest_update_id >= 0 && highest_update_id != last_update_id)
        {
            await _update_store.SaveLastUpdateIdAsync(
                highest_update_id,
                cancellation_token);
        }

        return Result<IReadOnlyList<AssistantInboundMessage>>.Success(messages);
    }

    public async Task<Result> SendMessageAsync(
        long chat_id,
        AssistantReply reply,
        CancellationToken cancellation_token = default)
    {
        if (reply is null)
        {
            throw new ArgumentNullException(nameof(reply));
        }

        if (string.IsNullOrWhiteSpace(reply.Text))
        {
            return Result.Failure(TelegramErrors.MessageEmpty);
        }

        if (reply.Text.Length > maximum_message_length)
        {
            return Result.Failure(TelegramErrors.MessageTooLong);
        }

        if (reply.Buttons.Count > maximum_buttons)
        {
            return Result.Failure(TelegramErrors.Rejected);
        }

        if (reply.Buttons.Any(button =>
            Encoding.UTF8.GetByteCount(button.CallbackData) > maximum_callback_data_bytes))
        {
            return Result.Failure(TelegramErrors.CallbackDataTooLong);
        }

        var reply_markup = BuildReplyMarkup(reply.Buttons);
        var payload = new SendMessagePayload(
            chat_id,
            reply.Text,
            reply_markup,
            html_parse_mode);
        var response = await SendJsonAsync(
            $"bot{_token}/sendMessage",
            payload,
            cancellation_token);
        var result = ParseBooleanResponse(response);
        if (result.IsSuccess || result.Error!.Code != TelegramErrors.Rejected.Code)
        {
            return result;
        }

        // Si Telegram no pudo interpretar el HTML (un dato sin escapar), el
        // mensaje se reenvía como texto plano: es mejor perder la negrita que
        // dejar al usuario sin respuesta.
        var plain_payload = new SendMessagePayload(
            chat_id,
            AssistantText.ToPlainText(reply.Text),
            reply_markup,
            ParseMode: null);
        var plain_response = await SendJsonAsync(
            $"bot{_token}/sendMessage",
            plain_payload,
            cancellation_token);
        return ParseBooleanResponse(plain_response);
    }

    public async Task<Result> AnswerCallbackQueryAsync(
        string callback_query_id,
        string? text = null,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(callback_query_id))
        {
            return Result.Failure(TelegramErrors.Rejected);
        }

        var payload = new AnswerCallbackQueryPayload(
            callback_query_id.Trim(),
            string.IsNullOrWhiteSpace(text) ? null : text.Trim());
        var response = await SendJsonAsync(
            $"bot{_token}/answerCallbackQuery",
            payload,
            cancellation_token);
        return ParseBooleanResponse(response);
    }

    public async Task<Result<AssistantPhotoContent>> DownloadPhotoAsync(
        string file_id,
        CancellationToken cancellation_token = default)
    {
        var download = await DownloadContentAsync(
            file_id,
            maximum_photo_bytes,
            image_mime_type,
            cancellation_token);
        return download.IsFailure
            ? Result<AssistantPhotoContent>.Failure(download.Error!)
            : Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent(
                    download.Value!.Bytes,
                    download.Value.MimeType));
    }

    public async Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
        string file_id,
        CancellationToken cancellation_token = default) =>
        await DownloadContentAsync(
            file_id,
            maximum_voice_bytes,
            voice_mime_type,
            cancellation_token);

    private async Task<Result<AssistantAudioContent>> DownloadContentAsync(
        string file_id,
        int maximum_bytes,
        string default_mime_type,
        CancellationToken cancellation_token)
    {
        if (string.IsNullOrWhiteSpace(file_id))
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.FileNotFound);
        }

        var file_path = $"bot{_token}/getFile?file_id={Uri.EscapeDataString(file_id)}";
        var metadata_response = await SendRequestAsync(
            HttpMethod.Get,
            file_path,
            content: null,
            cancellation_token);
        if (metadata_response.IsFailure)
        {
            return Result<AssistantAudioContent>.Failure(metadata_response.Error!);
        }

        var metadata = Deserialize<TelegramFileResponse>(metadata_response.Value!);
        if (metadata is null)
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.InvalidResponse);
        }

        if (!metadata.Ok)
        {
            return Result<AssistantAudioContent>.Failure(
                MapError(HttpStatusCode.OK, metadata_response.Value!));
        }

        var file = metadata.Result;
        if (file is null || !IsValidFilePath(file.FilePath))
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.InvalidResponse);
        }

        if (file.FileSize is > 0 && file.FileSize > maximum_bytes)
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.FileTooLarge);
        }

        var download_path = $"file/bot{_token}/{file.FilePath}";
        try
        {
            using var response = await _http_client.GetAsync(
                BuildUri(download_path),
                HttpCompletionOption.ResponseHeadersRead,
                cancellation_token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<AssistantAudioContent>.Failure(TelegramErrors.FileNotFound);
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellation_token);
                return Result<AssistantAudioContent>.Failure(
                    MapError(response.StatusCode, body));
            }

            if (response.Content.Headers.ContentLength is > 0 &&
                response.Content.Headers.ContentLength > maximum_bytes)
            {
                return Result<AssistantAudioContent>.Failure(TelegramErrors.FileTooLarge);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellation_token);
            var bytes = await ReadBoundedAsync(
                stream,
                maximum_bytes,
                cancellation_token);
            if (bytes is null)
            {
                return Result<AssistantAudioContent>.Failure(TelegramErrors.FileTooLarge);
            }

            var media_type = ResolveMimeType(
                response.Content.Headers.ContentType?.MediaType,
                file.FilePath!,
                default_mime_type);
            return Result<AssistantAudioContent>.Success(
                new AssistantAudioContent(bytes, media_type));
        }
        catch (OperationCanceledException) when (!cancellation_token.IsCancellationRequested)
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.Unavailable);
        }
        catch (HttpRequestException)
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.Unavailable);
        }
        catch (IOException)
        {
            return Result<AssistantAudioContent>.Failure(TelegramErrors.Unavailable);
        }
    }

    private static Uri BuildUri(string path)
    {
        // El token contiene ':' y no se puede resolver como referencia relativa
        // (Uri lo interpretaría como un esquema). La URL se arma absoluta para
        // no depender de que el HttpClient traiga BaseAddress.
        return new Uri(base_address + path);
    }

    private async Task<Result<string>> SendJsonAsync<T>(
        string path,
        T payload,
        CancellationToken cancellation_token)
    {
        using var content = CreateJsonContent(payload);
        return await SendRequestAsync(
            HttpMethod.Post,
            path,
            content,
            cancellation_token);
    }

    private async Task<Result<string>> SendRequestAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken cancellation_token)
    {
        try
        {
            using var request = new HttpRequestMessage(
                method,
                BuildUri(path))
            {
                Content = content
            };
            using var response = await _http_client.SendAsync(request, cancellation_token);
            var body = await response.Content.ReadAsStringAsync(cancellation_token);
            if (!response.IsSuccessStatusCode)
            {
                return Result<string>.Failure(MapError(response.StatusCode, body));
            }

            return Result<string>.Success(body);
        }
        catch (OperationCanceledException) when (!cancellation_token.IsCancellationRequested)
        {
            return Result<string>.Failure(TelegramErrors.Unavailable);
        }
        catch (HttpRequestException)
        {
            return Result<string>.Failure(TelegramErrors.Unavailable);
        }
        catch (IOException)
        {
            return Result<string>.Failure(TelegramErrors.Unavailable);
        }
    }

    private static Result ParseBooleanResponse(Result<string> response)
    {
        if (response.IsFailure)
        {
            return Result.Failure(response.Error!);
        }

        var payload = Deserialize<TelegramBooleanResponse>(response.Value!);
        if (payload is null)
        {
            return Result.Failure(TelegramErrors.InvalidResponse);
        }

        return payload.Ok
            ? Result.Success()
            : Result.Failure(MapError(HttpStatusCode.OK, response.Value!));
    }

    private static AssistantInboundMessage? MapUpdate(TelegramUpdate update)
    {
        if (update.Message is not null)
        {
            return MapMessage(update.UpdateId, update.Message);
        }

        if (update.CallbackQuery is not null)
        {
            return MapCallbackQuery(update.UpdateId, update.CallbackQuery);
        }

        // Mensajes editados, de canal u otros eventos no forman parte del
        // asistente, pero su update_id igual se consume para avanzar el offset.
        return null;
    }

    private static AssistantInboundMessage? MapMessage(
        long update_id,
        TelegramMessage message)
    {
        if (message.Chat is null || message.From is null)
        {
            return null;
        }

        var photo = SelectPhoto(message.Photo) ?? SelectImageDocument(message.Document);
        var voice = SelectVoice(message.Voice)
            ?? SelectAudio(message.Audio)
            ?? SelectAudioDocument(message.Document);
        var text = string.IsNullOrWhiteSpace(message.Text) ? message.Caption : message.Text;
        text = string.IsNullOrWhiteSpace(text) ? null : text;

        if (photo is null && voice is null && text is null)
        {
            return null;
        }

        return new AssistantInboundMessage(
            update_id,
            message.Chat.Id,
            message.From.Id,
            text,
            photo,
            CallbackData: null,
            DisplayName(message.From),
            Voice: voice);
    }

    private static AssistantInboundMessage? MapCallbackQuery(
        long update_id,
        TelegramCallbackQuery callback_query)
    {
        if (callback_query.From is null ||
            string.IsNullOrWhiteSpace(callback_query.Data))
        {
            return null;
        }

        var chat_id = callback_query.Message?.Chat?.Id ?? callback_query.From.Id;
        return new AssistantInboundMessage(
            update_id,
            chat_id,
            callback_query.From.Id,
            Text: null,
            Photo: null,
            callback_query.Data,
            DisplayName(callback_query.From),
            callback_query.Id);
    }

    private static AssistantPhoto? SelectPhoto(
        IReadOnlyList<TelegramPhotoSize>? sizes)
    {
        var largest = sizes?
            .Where(size => !string.IsNullOrWhiteSpace(size.FileId))
            .OrderByDescending(size => size.FileSize ?? 0)
            .ThenByDescending(size => (long)size.Width * size.Height)
            .FirstOrDefault();
        return largest is null
            ? null
            : new AssistantPhoto(
                largest.FileId,
                largest.FileUniqueId,
                largest.FileSize ?? 0,
                image_mime_type,
                largest.Width,
                largest.Height);
    }

    private static AssistantPhoto? SelectImageDocument(TelegramDocument? document)
    {
        if (document is null ||
            string.IsNullOrWhiteSpace(document.FileId) ||
            document.MimeType is null ||
            !document.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return new AssistantPhoto(
            document.FileId,
            document.FileUniqueId,
            document.FileSize ?? 0,
            document.MimeType,
            Width: 0,
            Height: 0);
    }

    private static AssistantVoice? SelectVoice(TelegramVoice? voice)
    {
        if (voice is null || string.IsNullOrWhiteSpace(voice.FileId))
        {
            return null;
        }

        return new AssistantVoice(
            voice.FileId,
            voice.FileUniqueId,
            voice.FileSize ?? 0,
            voice.DurationSeconds,
            string.IsNullOrWhiteSpace(voice.MimeType) ? voice_mime_type : voice.MimeType);
    }

    private static AssistantVoice? SelectAudio(TelegramAudio? audio)
    {
        if (audio is null || string.IsNullOrWhiteSpace(audio.FileId))
        {
            return null;
        }

        return new AssistantVoice(
            audio.FileId,
            audio.FileUniqueId,
            audio.FileSize ?? 0,
            audio.DurationSeconds,
            string.IsNullOrWhiteSpace(audio.MimeType) ? null : audio.MimeType);
    }

    private static AssistantVoice? SelectAudioDocument(TelegramDocument? document)
    {
        if (document is null ||
            string.IsNullOrWhiteSpace(document.FileId) ||
            document.MimeType is null ||
            !document.MimeType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Un documento no informa duración; el límite de tamaño sigue aplicando.
        return new AssistantVoice(
            document.FileId,
            document.FileUniqueId,
            document.FileSize ?? 0,
            DurationSeconds: 0,
            document.MimeType);
    }

    /// <summary>
    /// El servidor de archivos de Telegram suele responder
    /// <c>application/octet-stream</c>. Ese tipo no sirve para validar la foto
    /// ni para Gemini, así que se deduce de la extensión del archivo.
    /// </summary>
    private static string ResolveMimeType(
        string? header_mime_type,
        string file_path,
        string default_mime_type)
    {
        var expected_family = default_mime_type[..(default_mime_type.IndexOf('/') + 1)];
        if (!string.IsNullOrWhiteSpace(header_mime_type) &&
            header_mime_type.StartsWith(expected_family, StringComparison.OrdinalIgnoreCase))
        {
            return header_mime_type;
        }

        var inferred = Path.GetExtension(file_path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".heic" => "image/heic",
            ".heif" => "image/heif",
            ".oga" or ".ogg" or ".opus" => "audio/ogg",
            ".mp3" => "audio/mpeg",
            ".m4a" or ".mp4" => "audio/mp4",
            ".aac" => "audio/aac",
            ".wav" => "audio/wav",
            ".flac" => "audio/flac",
            _ => null
        };
        return inferred is not null &&
            inferred.StartsWith(expected_family, StringComparison.Ordinal)
            ? inferred
            : default_mime_type;
    }

    private static string? DisplayName(TelegramUser user)
    {
        if (!string.IsNullOrWhiteSpace(user.Username))
        {
            return "@" + user.Username.TrimStart('@');
        }

        return string.IsNullOrWhiteSpace(user.FirstName)
            ? null
            : user.FirstName.Trim();
    }

    private static bool IsValidFilePath(string? file_path) =>
        !string.IsNullOrWhiteSpace(file_path) &&
        !file_path.StartsWith('/') &&
        !file_path.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
        !file_path.Contains("..", StringComparison.Ordinal);

    private static async Task<byte[]?> ReadBoundedAsync(
        Stream stream,
        int maximum_bytes,
        CancellationToken cancellation_token)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(), cancellation_token);
            if (read == 0)
            {
                return memory.ToArray();
            }

            if (memory.Length + read > maximum_bytes)
            {
                return null;
            }

            memory.Write(buffer, 0, read);
        }
    }

    private static ReplyMarkup? BuildReplyMarkup(
        IReadOnlyList<AssistantButton> buttons)
    {
        if (buttons.Count == 0)
        {
            return null;
        }

        var rows = new List<IReadOnlyList<TelegramInlineKeyboardButton>>(buttons.Count);
        List<TelegramInlineKeyboardButton>? action_row = null;
        foreach (var button in buttons)
        {
            var telegram_button = new TelegramInlineKeyboardButton(
                button.Label,
                button.CallbackData);
            if (button.Kind != AssistantButtonKind.Action)
            {
                action_row = null;
                rows.Add([telegram_button]);
                continue;
            }

            // Las acciones consecutivas comparten fila (hasta tres) para que
            // «Guardar | Cancelar» se vean juntas y no ocupen media pantalla.
            if (action_row is null || action_row.Count >= maximum_actions_per_row)
            {
                action_row = [];
                rows.Add(action_row);
            }

            action_row.Add(telegram_button);
        }

        return new ReplyMarkup(rows);
    }

    private static Error MapError(HttpStatusCode status_code, string? body)
    {
        var telegram_code = ReadErrorCode(body);
        var effective_code = telegram_code ?? (int)status_code;
        return effective_code switch
        {
            401 or 403 => TelegramErrors.Unauthorized,
            409 => TelegramErrors.Conflict,
            429 => TelegramErrors.RateLimited,
            _ when (int)status_code >= 500 => TelegramErrors.Unavailable,
            _ => TelegramErrors.Rejected
        };
    }

    private static int? ReadErrorCode(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("error_code", out var code) &&
                   code.TryGetInt32(out var value)
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? Deserialize<T>(string body)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, json_options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static StringContent CreateJsonContent<T>(T payload) =>
        new(
            JsonSerializer.Serialize(payload, json_options),
            Encoding.UTF8,
            "application/json");

    private sealed record TelegramUpdatesResponse(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("result")] IReadOnlyList<TelegramUpdate>? Result,
        [property: JsonPropertyName("error_code")] int? ErrorCode,
        [property: JsonPropertyName("description")] string? Description);

    private sealed record TelegramBooleanResponse(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("error_code")] int? ErrorCode,
        [property: JsonPropertyName("description")] string? Description);

    private sealed record TelegramFileResponse(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("result")] TelegramFile? Result,
        [property: JsonPropertyName("error_code")] int? ErrorCode,
        [property: JsonPropertyName("description")] string? Description);

    private sealed record TelegramFile(
        [property: JsonPropertyName("file_id")] string FileId,
        [property: JsonPropertyName("file_unique_id")] string? FileUniqueId,
        [property: JsonPropertyName("file_size")] long? FileSize,
        [property: JsonPropertyName("file_path")] string? FilePath);

    private sealed record TelegramUpdate(
        [property: JsonPropertyName("update_id")] long UpdateId,
        [property: JsonPropertyName("message")] TelegramMessage? Message,
        [property: JsonPropertyName("callback_query")] TelegramCallbackQuery? CallbackQuery);

    private sealed record TelegramMessage(
        [property: JsonPropertyName("message_id")] long MessageId,
        [property: JsonPropertyName("from")] TelegramUser? From,
        [property: JsonPropertyName("chat")] TelegramChat? Chat,
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("caption")] string? Caption,
        [property: JsonPropertyName("photo")] IReadOnlyList<TelegramPhotoSize>? Photo,
        [property: JsonPropertyName("document")] TelegramDocument? Document,
        [property: JsonPropertyName("voice")] TelegramVoice? Voice,
        [property: JsonPropertyName("audio")] TelegramAudio? Audio = null);

    private sealed record TelegramAudio(
        [property: JsonPropertyName("file_id")] string FileId,
        [property: JsonPropertyName("file_unique_id")] string? FileUniqueId,
        [property: JsonPropertyName("duration")] int DurationSeconds,
        [property: JsonPropertyName("mime_type")] string? MimeType,
        [property: JsonPropertyName("file_size")] long? FileSize);

    private sealed record TelegramUser(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("first_name")] string? FirstName,
        [property: JsonPropertyName("username")] string? Username);

    private sealed record TelegramChat(
        [property: JsonPropertyName("id")] long Id);

    private sealed record TelegramPhotoSize(
        [property: JsonPropertyName("file_id")] string FileId,
        [property: JsonPropertyName("file_unique_id")] string? FileUniqueId,
        [property: JsonPropertyName("width")] int Width,
        [property: JsonPropertyName("height")] int Height,
        [property: JsonPropertyName("file_size")] long? FileSize);

    private sealed record TelegramDocument(
        [property: JsonPropertyName("file_id")] string FileId,
        [property: JsonPropertyName("file_unique_id")] string? FileUniqueId,
        [property: JsonPropertyName("file_name")] string? FileName,
        [property: JsonPropertyName("mime_type")] string? MimeType,
        [property: JsonPropertyName("file_size")] long? FileSize);

    private sealed record TelegramVoice(
        [property: JsonPropertyName("file_id")] string FileId,
        [property: JsonPropertyName("file_unique_id")] string? FileUniqueId,
        [property: JsonPropertyName("duration")] int DurationSeconds,
        [property: JsonPropertyName("mime_type")] string? MimeType,
        [property: JsonPropertyName("file_size")] long? FileSize);

    private sealed record TelegramCallbackQuery(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("from")] TelegramUser? From,
        [property: JsonPropertyName("message")] TelegramMessage? Message,
        [property: JsonPropertyName("data")] string? Data);

    private sealed record SendMessagePayload(
        [property: JsonPropertyName("chat_id")] long ChatId,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("reply_markup")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        ReplyMarkup? ReplyMarkup,
        [property: JsonPropertyName("parse_mode")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ParseMode);

    private sealed record ReplyMarkup(
        [property: JsonPropertyName("inline_keyboard")]
        IReadOnlyList<IReadOnlyList<TelegramInlineKeyboardButton>> InlineKeyboard);

    private sealed record TelegramInlineKeyboardButton(
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("callback_data")] string CallbackData);

    private sealed record AnswerCallbackQueryPayload(
        [property: JsonPropertyName("callback_query_id")] string CallbackQueryId,
        [property: JsonPropertyName("text")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Text);
}
