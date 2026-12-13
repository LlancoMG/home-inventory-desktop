using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Orquestador principal del asistente (CU-80 a CU-83). Recibe mensajes o
/// fotos normalizados, aplica reglas deterministas primero y delega consultas,
/// altas por foto, altas por texto y sugerencias de comidas a los manejadores
/// correspondientes.
/// </summary>
public sealed class AssistantOrchestrator
{
    private readonly AssistantQueryHandler _query_handler;
    private readonly AssistantPhotoLoadHandler _photo_handler;
    private readonly AssistantTextLoadHandler _text_handler;
    private readonly AssistantMealHandler _meal_handler;
    private readonly AssistantItemActionHandler? _action_handler;
    private readonly AssistantVoiceHandler? _voice_handler;
    private readonly AssistantExpiryHandler? _expiry_handler;
    private readonly AssistantLoanHandler? _loan_handler;
    private readonly AssistantLoanReturnHandler? _loan_return_handler;

    public AssistantOrchestrator(
        AssistantQueryHandler query_handler,
        AssistantPhotoLoadHandler photo_handler,
        AssistantTextLoadHandler text_handler,
        AssistantMealHandler meal_handler,
        AssistantItemActionHandler? action_handler = null,
        AssistantVoiceHandler? voice_handler = null,
        AssistantExpiryHandler? expiry_handler = null,
        AssistantLoanHandler? loan_handler = null,
        AssistantLoanReturnHandler? loan_return_handler = null)
    {
        _query_handler = query_handler ?? throw new ArgumentNullException(nameof(query_handler));
        _photo_handler = photo_handler ?? throw new ArgumentNullException(nameof(photo_handler));
        _text_handler = text_handler ?? throw new ArgumentNullException(nameof(text_handler));
        _meal_handler = meal_handler ?? throw new ArgumentNullException(nameof(meal_handler));
        _action_handler = action_handler;
        _voice_handler = voice_handler;
        _expiry_handler = expiry_handler;
        _loan_handler = loan_handler;
        _loan_return_handler = loan_return_handler;
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandleAsync(
        AssistantInboundMessage message,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.HasCallback)
        {
            return await HandleCallbackAsync(
                message.ChatId,
                message.CallbackData!,
                cancellation_token);
        }

        if (message.HasVoice && _voice_handler is not null)
        {
            var transcript = await _voice_handler.TranscribeAsync(
                message.Voice!,
                cancellation_token);
            if (transcript.IsFailure)
            {
                return ConvertError(transcript.Error!);
            }

            // La nota de voz se procesa exactamente como si el usuario hubiera
            // escrito la transcripción; antes se muestra lo que se entendió para
            // que el usuario detecte enseguida un error de transcripción.
            var voice_result = await HandleAsync(
                message with
                {
                    Voice = null,
                    Text = transcript.Value
                },
                cancellation_token);
            return voice_result.IsSuccess
                ? Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(
                        $"{AssistantText.icon_voice} Entendí: {AssistantText.Italic(transcript.Value)}"),
                    .. voice_result.Value!
                ])
                : voice_result;
        }

        if (message.HasPhoto)
        {
            return ConvertExpectedErrors(
                await _photo_handler.StartFromPhotoAsync(
                    message.ChatId,
                    message.Photo!,
                    cancellation_token));
        }

        var text = (message.Text ?? string.Empty).Trim();
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand)
        {
            switch (command.Intent)
            {
                case AssistantIntent.Help:
                    return Result<IReadOnlyList<AssistantReply>>.Success([
                        new AssistantReply(AssistantQueryHandler.help_text)
                    ]);
                case AssistantIntent.Cancel:
                    if (_loan_handler?.Cancel(message.ChatId) ?? false)
                    {
                        return Result<IReadOnlyList<AssistantReply>>.Success([
                            new AssistantReply(
                                AssistantText.Cancelled(AssistantLoanHandler.cancelled_detail))
                        ]);
                    }

                    if (_loan_return_handler?.Cancel(message.ChatId) ?? false)
                    {
                        return Result<IReadOnlyList<AssistantReply>>.Success([
                            new AssistantReply(
                                AssistantText.Cancelled(AssistantLoanReturnHandler.cancelled_detail))
                        ]);
                    }

                    var action_cancelled = _action_handler?.Cancel(message.ChatId) ?? false;
                    var cancel_reply = _photo_handler.Cancel(message.ChatId);
                    return action_cancelled
                        ? Result<IReadOnlyList<AssistantReply>>.Success([
                            new AssistantReply(
                                AssistantText.Cancelled("No se eliminó ni movió nada."))
                        ])
                        : ConvertExpectedErrors(cancel_reply);
                case AssistantIntent.LoadFromPhoto:
                    if (HasAnyPendingOperation(message.ChatId))
                    {
                        return OperationInProgressReply();
                    }

                    return Result<IReadOnlyList<AssistantReply>>.Success([
                        new AssistantReply(AssistantPhotoLoadHandler.load_prompt_text)
                    ]);
                case AssistantIntent.AddItem:
                    if (HasAnyPendingOperation(message.ChatId))
                    {
                        return OperationInProgressReply();
                    }

                    return ConvertExpectedErrors(
                        await StartTextLoadAsync(
                            message.ChatId,
                            text,
                            cancellation_token));
                case AssistantIntent.DeleteItem:
                    if (_action_handler is null)
                    {
                        return Result<IReadOnlyList<AssistantReply>>.Success([
                            new AssistantReply(AssistantQueryHandler.help_text)
                        ]);
                    }

                    if (HasAnyPendingOperation(message.ChatId))
                    {
                        return OperationInProgressReply();
                    }

                    return ConvertExpectedErrors(
                        await _action_handler.StartDeleteAsync(
                            message.ChatId,
                            text,
                            cancellation_token));
                case AssistantIntent.MoveItem:
                    if (_action_handler is null)
                    {
                        return Result<IReadOnlyList<AssistantReply>>.Success([
                            new AssistantReply(AssistantQueryHandler.help_text)
                        ]);
                    }

                    if (HasAnyPendingOperation(message.ChatId))
                    {
                        return OperationInProgressReply();
                    }

                    return ConvertExpectedErrors(
                        await _action_handler.StartMoveAsync(
                            message.ChatId,
                            text,
                            cancellation_token));
                case AssistantIntent.LendItem:
                    return await StartLoanAsync(message.ChatId, text, cancellation_token);
                case AssistantIntent.ReturnLoan:
                    return await StartReturnAsync(message.ChatId, text, cancellation_token);
                case AssistantIntent.ListLoans:
                    return await ListLoansAsync(text, cancellation_token);
                case AssistantIntent.SuggestMeals:
                    return ConvertExpectedErrors(
                        await _meal_handler.SuggestAsync(text, cancellation_token));
                case AssistantIntent.Notifications:
                    return ConvertSingleReply(
                        await _query_handler.AnswerNotificationsAsync(cancellation_token));
                case AssistantIntent.ExpiringSoon:
                    return await AnswerExpiryAsync(
                        message.ChatId,
                        AssistantExpiryPlanner.ParseCommandDays(command.Argument),
                        text,
                        cancellation_token);
                case AssistantIntent.FindItem:
                case AssistantIntent.CheckStock:
                    return await AnswerQueryAsync(
                        message.ChatId,
                        text,
                        cancellation_token);
                default:
                    return Result<IReadOnlyList<AssistantReply>>.Success([
                        new AssistantReply(AssistantQueryHandler.help_text)
                    ]);
            }
        }

        if (_photo_handler.HasPendingOperation(message.ChatId))
        {
            return ConvertExpectedErrors(
                await _photo_handler.HandlePendingTextAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (_text_handler.HasPendingOperation(message.ChatId))
        {
            return ConvertExpectedErrors(
                await _text_handler.HandlePendingTextAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (_loan_return_handler is not null
            && _loan_return_handler.HasPendingOperation(message.ChatId))
        {
            return ConvertExpectedErrors(
                await _loan_return_handler.HandlePendingTextAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (_loan_handler is not null
            && _loan_handler.HasPendingOperation(message.ChatId))
        {
            return ConvertExpectedErrors(
                await _loan_handler.HandlePendingTextAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (_action_handler is not null
            && _action_handler.HasPendingOperation(message.ChatId))
        {
            return ConvertExpectedErrors(
                await _action_handler.HandlePendingTextAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (command.Intent == AssistantIntent.LendItem)
        {
            return await StartLoanAsync(message.ChatId, text, cancellation_token);
        }

        if (command.Intent == AssistantIntent.ReturnLoan)
        {
            return await StartReturnAsync(message.ChatId, text, cancellation_token);
        }

        if (command.Intent == AssistantIntent.ListLoans)
        {
            return await ListLoansAsync(text, cancellation_token);
        }

        if (command.Intent == AssistantIntent.DeleteItem)
        {
            return _action_handler is null
                ? Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(AssistantQueryHandler.help_text)
                ])
                : ConvertExpectedErrors(
                    await _action_handler.StartDeleteAsync(
                        message.ChatId,
                        text,
                        cancellation_token));
        }

        if (command.Intent == AssistantIntent.MoveItem)
        {
            return _action_handler is null
                ? Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(AssistantQueryHandler.help_text)
                ])
                : ConvertExpectedErrors(
                    await _action_handler.StartMoveAsync(
                        message.ChatId,
                        text,
                        cancellation_token));
        }

        if (command.Intent == AssistantIntent.AddItem)
        {
            return ConvertExpectedErrors(
                await StartTextLoadAsync(
                    message.ChatId,
                    text,
                    cancellation_token));
        }

        if (command.Intent == AssistantIntent.SuggestMeals)
        {
            return ConvertExpectedErrors(
                await _meal_handler.SuggestAsync(text, cancellation_token));
        }

        if (command.Intent == AssistantIntent.Notifications)
        {
            return ConvertSingleReply(
                await _query_handler.AnswerNotificationsAsync(cancellation_token));
        }

        if (command.Intent == AssistantIntent.ExpiringSoon)
        {
            AssistantExpiryPlanner.TryParse(text, out var days);
            return await AnswerExpiryAsync(message.ChatId, days, text, cancellation_token);
        }

        if (text.Length == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantQueryHandler.help_text)
            ]);
        }

        return await AnswerQueryAsync(message.ChatId, text, cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> HandleCallbackAsync(
        long chat_id,
        string callback_data,
        CancellationToken cancellation_token)
    {
        if (callback_data.StartsWith(AssistantQueryHandler.callback_prefix, StringComparison.Ordinal))
        {
            var selection = await _query_handler.SelectAsync(
                chat_id,
                callback_data,
                cancellation_token);
            return ConvertSingleReply(selection);
        }

        if (AssistantTextLoadHandler.IsTextCallback(callback_data))
        {
            return ConvertExpectedErrors(
                await _text_handler.HandleCallbackAsync(
                    chat_id,
                    callback_data,
                    cancellation_token));
        }

        if (AssistantItemActionHandler.IsActionCallback(callback_data))
        {
            return _action_handler is null
                ? Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(AssistantText.Warning(AssistantErrors.InvalidToken.Message))
                ])
                : ConvertExpectedErrors(
                    await _action_handler.HandleCallbackAsync(
                        chat_id,
                        callback_data,
                        cancellation_token));
        }

        if (AssistantLoanReturnHandler.IsReturnCallback(callback_data))
        {
            if (_loan_return_handler is null)
            {
                return Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(AssistantText.Warning(AssistantErrors.InvalidToken.Message))
                ]);
            }

            // El botón de la lista empieza una operación nueva: no puede pisar otra.
            if (callback_data == AssistantLoanReturnHandler.start_return_callback
                && HasAnyPendingOperation(chat_id))
            {
                return OperationInProgressReply();
            }

            return ConvertExpectedErrors(
                await _loan_return_handler.HandleCallbackAsync(
                    chat_id,
                    callback_data,
                    cancellation_token));
        }

        if (AssistantLoanHandler.IsLoanCallback(callback_data))
        {
            return _loan_handler is null
                ? Result<IReadOnlyList<AssistantReply>>.Success([
                    new AssistantReply(AssistantText.Warning(AssistantErrors.InvalidToken.Message))
                ])
                : ConvertExpectedErrors(
                    await _loan_handler.HandleCallbackAsync(
                        chat_id,
                        callback_data,
                        cancellation_token));
        }

        return ConvertExpectedErrors(
            await _photo_handler.HandleCallbackAsync(
                chat_id,
                callback_data,
                cancellation_token));
    }

    /// <summary>
    /// Un pedido con varios artículos («guardá leche, arroz y fideos») va al
    /// flujo de carga múltiple; uno solo sigue con el alta por texto.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> StartTextLoadAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token)
    {
        var command = AssistantIntentParser.Parse(text);
        var requests = command.IsCommand
            ? AssistantTextLoadPlanner.ParseCommandItems(command.Argument)
            : AssistantTextLoadPlanner.ParseItems(text);
        return requests.Count > 1
            ? await _photo_handler.StartFromTextItemsAsync(chat_id, requests, cancellation_token)
            : await _text_handler.StartFromTextAsync(chat_id, text, cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> AnswerExpiryAsync(
        long chat_id,
        int? days,
        string text,
        CancellationToken cancellation_token)
    {
        if (_expiry_handler is null)
        {
            // Sin manejador de vencimientos se responde como una consulta común.
            return await AnswerQueryAsync(chat_id, text, cancellation_token);
        }

        return ConvertExpectedErrors(
            await _expiry_handler.AnswerAsync(days, cancellation_token));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> StartLoanAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token)
    {
        if (_loan_handler is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantQueryHandler.help_text)
            ]);
        }

        if (HasAnyPendingOperation(chat_id))
        {
            return OperationInProgressReply();
        }

        return ConvertExpectedErrors(
            await _loan_handler.StartAsync(chat_id, text, cancellation_token));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> StartReturnAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token)
    {
        if (_loan_return_handler is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantQueryHandler.help_text)
            ]);
        }

        if (HasAnyPendingOperation(chat_id))
        {
            return OperationInProgressReply();
        }

        return ConvertExpectedErrors(
            await _loan_return_handler.StartAsync(chat_id, text, cancellation_token));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ListLoansAsync(
        string text,
        CancellationToken cancellation_token)
    {
        if (_loan_return_handler is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantQueryHandler.help_text)
            ]);
        }

        return ConvertExpectedErrors(
            await _loan_return_handler.ListAsync(text, cancellation_token));
    }

    private bool HasAnyPendingOperation(long chat_id) =>
        _photo_handler.HasPendingOperation(chat_id)
        || _text_handler.HasPendingOperation(chat_id)
        || (_action_handler?.HasPendingOperation(chat_id) ?? false)
        || (_loan_handler?.HasPendingOperation(chat_id) ?? false)
        || (_loan_return_handler?.HasPendingOperation(chat_id) ?? false);

    private static Result<IReadOnlyList<AssistantReply>> OperationInProgressReply() =>
        Result<IReadOnlyList<AssistantReply>>.Success([
            new AssistantReply(AssistantText.Warning(AssistantErrors.OperationInProgress.Message))
        ]);

    private async Task<Result<IReadOnlyList<AssistantReply>>> AnswerQueryAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token)
    {
        var query_result = await _query_handler.AnswerAsync(
            chat_id,
            text,
            cancellation_token);
        return ConvertSingleReply(query_result);
    }

    private static Result<IReadOnlyList<AssistantReply>> ConvertSingleReply(
        Result<AssistantReply> result)
    {
        if (result.IsSuccess)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success(
                AssistantMessageChunker.Split(result.Value!));
        }

        return ConvertError(result.Error!);
    }

    private static Result<IReadOnlyList<AssistantReply>> ConvertExpectedErrors(
        Result<IReadOnlyList<AssistantReply>> result) =>
        result.IsSuccess ? result : ConvertError(result.Error!);

    private static Result<IReadOnlyList<AssistantReply>> ConvertError(Error error) =>
        error.Type is ErrorType.Validation or ErrorType.Conflict or ErrorType.NotFound or ErrorType.Unavailable
            ? Result<IReadOnlyList<AssistantReply>>.Success([new AssistantReply(AssistantErrorMessages.Describe(error))])
            : Result<IReadOnlyList<AssistantReply>>.Failure(error);
}
