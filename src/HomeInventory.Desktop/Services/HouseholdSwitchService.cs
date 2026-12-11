using HomeInventory.Application.Common;
using HomeInventory.Desktop.Data;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Desktop.Services;

/// <summary>Un hogar de la instalación, tal como se muestra en el selector.</summary>
public sealed record HouseholdOption(Guid Id, string Name, bool IsActive);

/// <summary>
/// Varios hogares en la misma instalación (T-15.04). Cada hogar tiene sus propias
/// cuentas; «pertenecer» a varios hogares es tener una cuenta con el mismo nombre de
/// usuario en cada uno. Los datos siguen aislados por el filtro de hogar del contexto.
/// </summary>
public sealed class HouseholdSwitchService
{
    private readonly InventoryDatabase _database;
    private readonly SessionService? _session;
    private readonly IClock _clock;

    public HouseholdSwitchService(InventoryDatabase database, SessionService? session = null, IClock? clock = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _session = session;
        _clock = clock ?? new SystemClock();
    }

    public Guid ActiveHouseholdId => _database.HouseholdId;

    /// <summary>Todos los hogares activos de la instalación (selector del inicio de sesión).</summary>
    public async Task<IReadOnlyList<HouseholdOption>> ListAllAsync(CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext();
        var households = await db_context.Households
            .IgnoreQueryFilters()
            .Where(household => household.DeletedAtUtc == null)
            .Select(household => new { household.Id, household.Name })
            .ToListAsync(cancellation_token);

        return households
            .OrderBy(household => household.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(household => new HouseholdOption(household.Id, household.Name, household.Id == ActiveHouseholdId))
            .ToList();
    }

    /// <summary>Hogares donde existe una cuenta activa con el nombre de usuario de la sesión.</summary>
    public async Task<IReadOnlyList<HouseholdOption>> ListForCurrentUserAsync(CancellationToken cancellation_token = default)
    {
        var account = await LoadCurrentAccountAsync(cancellation_token);
        if (account is null)
        {
            return [];
        }

        await using var db_context = _database.CreateContext();
        var household_ids = await db_context.UserAccounts
            .IgnoreQueryFilters()
            .Where(user => user.NormalizedUsername == account.NormalizedUsername && user.DeletedAtUtc == null)
            .Select(user => user.HouseholdId)
            .ToListAsync(cancellation_token);

        var all_households = await ListAllAsync(cancellation_token);
        return all_households.Where(household => household_ids.Contains(household.Id)).ToList();
    }

    /// <summary>
    /// Crea un hogar vacío (con las categorías del sistema) y copia en él la cuenta de
    /// la sesión como administradora, con la misma contraseña. Solo para administradores.
    /// </summary>
    public async Task<Result<HouseholdOption>> CreateAsync(string name, CancellationToken cancellation_token = default)
    {
        if (_session is null || !_session.IsAdministrator)
        {
            return Result<HouseholdOption>.Failure(new Error(
                "Household.AdministratorRequired", "Solo un administrador puede crear hogares.", ErrorType.Unauthorized));
        }

        var account = await LoadCurrentAccountAsync(cancellation_token);
        if (account is null)
        {
            return Result<HouseholdOption>.Failure(new Error(
                "Household.NoSession", "Inicia sesión para crear un hogar.", ErrorType.Validation));
        }

        var household_id = Guid.CreateVersion7();
        var household_result = Household.Create(household_id, name);
        if (!household_result.IsSuccess)
        {
            return Result<HouseholdOption>.Failure(new Error(
                household_result.Error!.Code, household_result.Error.Message, ErrorType.Validation));
        }

        var account_result = UserAccount.Create(
            household_id,
            account.Username,
            account.DisplayName,
            account.PasswordHash,
            _clock.UtcNow,
            UserRole.Administrator);
        if (!account_result.IsSuccess)
        {
            return Result<HouseholdOption>.Failure(new Error(
                account_result.Error!.Code, account_result.Error.Message, ErrorType.Validation));
        }

        // Sin usuario en el contexto, como el primer registro de un hogar nuevo:
        // la cuenta todavía no existe para comprobar su rol.
        await using (var db_context = _database.CreateContextForHousehold(household_id))
        {
            db_context.Households.Add(household_result.Value!);
            db_context.UserAccounts.Add(account_result.Value!);
            await db_context.SaveChangesAsync(cancellation_token);
        }

        await using (var db_context = _database.CreateContextForHousehold(household_id, account_result.Value!.Id))
        {
            await new SystemCategorySeeder().SeedAsync(db_context, cancellation_token);
        }

        return Result<HouseholdOption>.Success(new HouseholdOption(household_id, household_result.Value!.Name, false));
    }

    /// <summary>
    /// Deja elegido otro hogar. Sin sesión (pantalla de inicio) el cambio rige ya;
    /// con sesión, quien llama debe reiniciar la app para que todo lo abra de nuevo.
    /// </summary>
    public async Task<Result> SwitchToAsync(Guid household_id, CancellationToken cancellation_token = default)
    {
        var households = _session?.IsAuthenticated == true
            ? await ListForCurrentUserAsync(cancellation_token)
            : await ListAllAsync(cancellation_token);
        if (households.All(household => household.Id != household_id))
        {
            return Result.Failure(new Error(
                "Household.NotAvailable", "Ese hogar no existe o tu cuenta no pertenece a él.", ErrorType.NotFound));
        }

        _database.SwitchHousehold(household_id);
        return Result.Success();
    }

    /// <summary>
    /// Elimina un hogar (borrado lógico: deja de aparecer, los datos quedan en la base).
    /// Solo puede hacerlo quien es administrador en ese hogar y nunca el último hogar.
    /// Si era el hogar activo, deja elegido otro de la cuenta.
    /// </summary>
    /// <returns><c>true</c> si cambió el hogar activo y hay que reiniciar la app.</returns>
    public async Task<Result<bool>> DeleteAsync(Guid household_id, CancellationToken cancellation_token = default)
    {
        var account = await LoadCurrentAccountAsync(cancellation_token);
        if (account is null)
        {
            return Result<bool>.Failure(new Error(
                "Household.NoSession", "Inicia sesión para eliminar un hogar.", ErrorType.Validation));
        }

        var mine = await ListForCurrentUserAsync(cancellation_token);
        if (mine.All(household => household.Id != household_id))
        {
            return Result<bool>.Failure(new Error(
                "Household.NotAvailable", "Ese hogar no existe o tu cuenta no pertenece a él.", ErrorType.NotFound));
        }

        if ((await ListAllAsync(cancellation_token)).Count <= 1)
        {
            return Result<bool>.Failure(new Error(
                "Household.LastOne", "No se puede eliminar el único hogar.", ErrorType.Conflict));
        }

        await using (var db_context = _database.CreateContextForHousehold(household_id))
        {
            var target_account = await db_context.UserAccounts
                .SingleOrDefaultAsync(user => user.NormalizedUsername == account.NormalizedUsername, cancellation_token);
            if (target_account?.Role != UserRole.Administrator)
            {
                return Result<bool>.Failure(new Error(
                    "Household.AdministratorRequired",
                    "Solo un administrador de ese hogar puede eliminarlo.",
                    ErrorType.Unauthorized));
            }

            // El borrado queda en la auditoría de ese hogar con su propia cuenta.
            await using var admin_context = _database.CreateContextForHousehold(household_id, target_account.Id);
            var household = await admin_context.Households.SingleAsync(cancellation_token);
            household.Delete(_clock.UtcNow);
            await admin_context.SaveChangesAsync(cancellation_token);
        }

        if (household_id != ActiveHouseholdId)
        {
            return Result<bool>.Success(false);
        }

        var replacement = mine.FirstOrDefault(household => household.Id != household_id)
            ?? (await ListAllAsync(cancellation_token)).First();
        _database.SwitchHousehold(replacement.Id);
        return Result<bool>.Success(true);
    }

    private async Task<UserAccount?> LoadCurrentAccountAsync(CancellationToken cancellation_token)
    {
        if (_session?.CurrentUser is not { } current_user)
        {
            return null;
        }

        // La cuenta vive en el hogar donde se inició la sesión, que puede no ser el activo.
        await using var db_context = _database.CreateContextForHousehold(current_user.HouseholdId);
        return await db_context.UserAccounts
            .SingleOrDefaultAsync(user => user.Id == _session.UserId, cancellation_token);
    }
}
