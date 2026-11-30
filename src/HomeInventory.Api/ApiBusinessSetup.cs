using HomeInventory.Application.Attachments;
using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Items;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Spaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeInventory.Api;

/// <summary>
/// Registra los casos de uso que consumen los endpoints de negocio. El host
/// sigue siendo responsable de IAppDbContext, ISearchService, IItemSearchIndexer
/// e IPhotoStorageService.
/// </summary>
public static class ApiBusinessSetup
{
    public static IServiceCollection AddHomeInventoryBusinessEndpoints(
        this IServiceCollection services)
    {
        services.TryAddSingleton<SpaceLayoutService>();

        services.TryAddScoped<CreateSpaceHandler>();
        services.TryAddScoped<UpdateSpaceHandler>();
        services.TryAddScoped<MoveSpaceHandler>();
        services.TryAddScoped<DeleteSpaceHandler>();
        services.TryAddScoped<GetSpaceTreeHandler>();
        services.TryAddScoped<GetSpaceContentsHandler>();
        services.TryAddScoped<GetSpaceLayoutHandler>();

        services.TryAddScoped<ListCategoriesHandler>();
        services.TryAddScoped<CreateCategoryHandler>();

        services.TryAddScoped<CreateItemHandler>();
        services.TryAddScoped<UpdateItemHandler>();
        services.TryAddScoped<DeleteItemHandler>();
        services.TryAddScoped<GetItemDetailHandler>();
        services.TryAddScoped<SearchItemsHandler>();

        services.TryAddScoped<AddStockHandler>();
        services.TryAddScoped<RemoveStockHandler>();
        services.TryAddScoped<AdjustStockHandler>();
        services.TryAddScoped<TransferLotHandler>();
        services.TryAddScoped<MoveItemHandler>();
        services.TryAddScoped<GetMovementHistoryHandler>();

        services.TryAddScoped<AttachPhotoHandler>();
        services.TryAddScoped<GetPhotoContentHandler>();

        services.TryAddScoped<LookupBarcodeHandler>();

        services.TryAddScoped<ListLoansHandler>();
        services.TryAddScoped<LendItemHandler>();
        services.TryAddScoped<ReturnLoanHandler>();

        services.TryAddScoped<ListNotificationsHandler>();
        services.TryAddScoped<MarkNotificationAsReadHandler>();

        services.TryAddScoped<EvaluateAlertsHandler>();
        services.TryAddScoped<GetAlertSettingsHandler>();
        services.TryAddScoped<UpdateAlertSettingsHandler>();

        return services;
    }
}
