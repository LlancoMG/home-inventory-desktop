using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Domain.Tests.Application.Assistant;

/// <summary>T-14.17: avisos a pedido y mensajes de error claros en el chat.</summary>
public sealed class AssistantNotificationsOnDemandTests
{
    [Theory]
    [InlineData("/avisos")]
    [InlineData("/notificaciones")]
    [InlineData("/resumen")]
    [InlineData("Mandame los avisos")]
    [InlineData("¿Tengo notificaciones?")]
    [InlineData("pasame el resumen")]
    public void IntentParser_RecognizesNotificationRequests(string text)
    {
        Assert.Equal(AssistantIntent.Notifications, AssistantIntentParser.Parse(text).Intent);
    }

    [Theory]
    [InlineData("¿Qué está por vencer?", AssistantIntent.ExpiringSoon)]
    [InlineData("guardá leche en la heladera", AssistantIntent.AddItem)]
    public void IntentParser_KeepsOtherIntents(string text, AssistantIntent expected)
    {
        Assert.Equal(expected, AssistantIntentParser.Parse(text).Intent);
    }

    [Fact]
    public void Help_MentionsNotificationsCommand()
    {
        Assert.Contains("/avisos", AssistantQueryHandler.help_text);
    }

    [Theory]
    [InlineData("AssistantModel.Unavailable", "Sin conexión con el asistente")]
    [InlineData("AssistantModel.Timeout", "La respuesta tardó demasiado")]
    [InlineData("AssistantModel.Unauthorized", "Preferencias › Asistente")]
    [InlineData("Telegram.Unavailable", "Problema de conexión con Telegram")]
    public void ErrorMessages_KnownErrors_ExplainWhatHappened(string code, string expected)
    {
        var error = new[]
        {
            AssistantModelErrors.Unavailable,
            AssistantModelErrors.Timeout,
            AssistantModelErrors.Unauthorized,
            TelegramErrors.Unavailable
        }.Single(candidate => candidate.Code == code);

        Assert.Contains(expected, AssistantErrorMessages.Describe(error));
    }

    [Fact]
    public void ErrorMessages_Exceptions_DistinguishConnectionFromUnexpected()
    {
        Assert.Contains("Sin conexión", AssistantErrorMessages.Describe(new HttpRequestException("sin red")));
        var unexpected = AssistantErrorMessages.Describe(new InvalidOperationException("detalle interno"));
        Assert.Contains("Algo salió mal", unexpected);
        Assert.DoesNotContain("detalle interno", unexpected);
    }

    [Fact]
    public void ErrorMessages_Validation_StaysAsShortWarning()
    {
        var message = AssistantErrorMessages.Describe(new Error("X.Bad", "Falta el nombre.", ErrorType.Validation));

        Assert.Equal(AssistantText.Warning("Falta el nombre."), message);
    }

    [Fact]
    public async Task AnswerNotifications_WithPending_ListsThemNow()
    {
        var inventory = CreateInventory(null, CreateNotification(NotificationType.LowStock, "Leche", "Quedan 0 de 2."));
        var handler = new AssistantQueryHandler(inventory, new UnusedModel(), new FixedClock());

        var reply = await handler.AnswerNotificationsAsync();

        Assert.True(reply.IsSuccess);
        Assert.Contains("Tus avisos pendientes", reply.Value!.Text);
        Assert.Contains("Leche", reply.Value.Text);
    }

    [Fact]
    public async Task AnswerNotifications_WithoutPending_SaysSo()
    {
        var handler = new AssistantQueryHandler(CreateInventory(), new UnusedModel(), new FixedClock());

        var reply = await handler.AnswerNotificationsAsync();

        Assert.Contains("No tenés avisos pendientes", reply.Value!.Text);
    }

    [Fact]
    public async Task AnswerNotifications_DatabaseError_ReturnsFailure()
    {
        var inventory = CreateInventory(new Error("Db.Broken", "No se pudo leer la base.", ErrorType.Unavailable));
        var handler = new AssistantQueryHandler(inventory, new UnusedModel(), new FixedClock());

        var reply = await handler.AnswerNotificationsAsync();

        Assert.True(reply.IsFailure);
        Assert.Contains("Servicio no disponible", AssistantErrorMessages.Describe(reply.Error!));
    }

    private static NotificationDto CreateNotification(NotificationType type, string title, string message) =>
        new(
            Guid.NewGuid(),
            null,
            type,
            NotificationSeverity.Warning,
            title,
            message,
            "Item",
            Guid.NewGuid(),
            $"{type}:{title}",
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero),
            null,
            null,
            null,
            null,
            1);

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class UnusedModel : IAssistantModel
    {
        public Task<Result<AssistantInterpretation>> InterpretAsync(string text, CancellationToken cancellation_token = default) =>
            throw new InvalidOperationException("No debería llamar al modelo.");

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(AssistantPhotoContent photo, CancellationToken cancellation_token = default) =>
            throw new InvalidOperationException("No debería llamar al modelo.");

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            throw new InvalidOperationException("No debería llamar al modelo.");

        public Task<Result<string>> TranscribeAudioAsync(AssistantAudioContent audio, CancellationToken cancellation_token = default) =>
            throw new InvalidOperationException("No debería llamar al modelo.");
    }

    private static IAssistantInventory CreateInventory(Error? failure = null, params NotificationDto[] notifications)
    {
        var inventory = System.Reflection.DispatchProxy.Create<IAssistantInventory, NotificationsOnlyInventory>();
        var proxy = (NotificationsOnlyInventory)(object)inventory;
        proxy.Failure = failure;
        proxy.Notifications = notifications;
        return inventory;
    }

    /// <summary>Doble que solo responde los avisos; cualquier otra llamada falla la prueba.</summary>
    public class NotificationsOnlyInventory : System.Reflection.DispatchProxy
    {
        public Error? Failure { get; set; }

        public IReadOnlyList<NotificationDto> Notifications { get; set; } = [];

        protected override object? Invoke(System.Reflection.MethodInfo? target_method, object?[]? args) =>
            target_method?.Name == nameof(IAssistantInventory.ListNotificationsAsync)
                ? Task.FromResult(Failure is { } failure
                    ? Result<IReadOnlyList<NotificationDto>>.Failure(failure)
                    : Result<IReadOnlyList<NotificationDto>>.Success(Notifications))
                : throw new NotSupportedException(target_method?.Name);
    }
}
