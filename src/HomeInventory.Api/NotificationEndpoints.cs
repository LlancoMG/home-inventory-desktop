using HomeInventory.Application.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class NotificationEndpoints
{
    public static RouteGroupBuilder MapNotificationEndpoints(this RouteGroupBuilder api)
    {
        var notifications = api.MapGroup("/notifications")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        notifications.MapGet("", ListAsync)
            .WithName("ListNotifications")
            .WithTags("Notificaciones")
            .Produces<IReadOnlyList<NotificationDto>>();

        notifications.MapPost("/{id:guid}/read", MarkAsReadAsync)
            .WithName("MarkNotificationAsRead")
            .WithTags("Notificaciones")
            .Produces<NotificationDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return notifications;
    }

    private static async Task<IResult> ListAsync(
        bool? onlyUnread,
        DateTimeOffset? since,
        ListNotificationsHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new ListNotificationsQuery(onlyUnread ?? false, since),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> MarkAsReadAsync(
        Guid id,
        MarkNotificationAsReadHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new MarkNotificationAsReadCommand(id),
            cancellation_token);
        return ApiResults.FromResult(result);
    }
}
