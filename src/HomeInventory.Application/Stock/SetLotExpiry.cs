using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record SetLotExpiryCommand(
    Guid LotId,
    DateOnly ExpiryDate);

/// <summary>
/// Corrige el vencimiento de un lote puntual. El asistente solo lo usa cuando
/// el artículo recién creado tiene un único lote activo.
/// </summary>
public sealed class SetLotExpiryHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public SetLotExpiryHandler(
        IAppDbContext db_context,
        IClock clock)
    {
        _db_context = db_context ?? throw new ArgumentNullException(nameof(db_context));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Result> HandleAsync(
        SetLotExpiryCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.LotId == Guid.Empty)
        {
            return Result.Failure(new Error(
                "Stock.LotRequired",
                "El lote es obligatorio.",
                ErrorType.Validation));
        }

        var lot = await _db_context.StockLots
            .FirstOrDefaultAsync(
                candidate => candidate.Id == command.LotId,
                cancellation_token);
        if (lot is null)
        {
            return Result.Failure(StockErrors.LotNotFound);
        }

        var change_result = lot.ChangeExpiry(
            command.ExpiryDate,
            _clock.UtcNow);
        if (!change_result.IsSuccess)
        {
            return Result.Failure(new Error(
                change_result.Error!.Code,
                change_result.Error.Message,
                ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
