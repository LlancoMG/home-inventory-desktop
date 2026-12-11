using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Data;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Mantiene la sesión activa y es la implementación real de ICurrentUser para
/// el escritorio. Cada operación abre un contexto propio sobre la base cifrada.
/// </summary>
public sealed class SessionService : ICurrentUser
{
    private readonly InventoryDatabase _database;
    private readonly IPasswordHasher _password_hasher;
    private readonly IClock _clock;

    private CurrentUser? _current_user;

    public SessionService(
        InventoryDatabase database,
        IPasswordHasher password_hasher,
        IClock? clock = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _password_hasher = password_hasher ?? throw new ArgumentNullException(nameof(password_hasher));
        _clock = clock ?? new SystemClock();
    }

    public CurrentUser? CurrentUser => _current_user;

    public bool IsAuthenticated => _current_user is not null;

    public Guid UserId => _current_user?.UserId ?? Guid.Empty;

    public Guid HouseholdId => _database.HouseholdId;

    // Sin sesión no se concede nada: la persistencia igual lee el rol real.
    public UserRole Role => _current_user?.Role ?? UserRole.ReadOnly;

    public bool IsAdministrator => RolePolicy.CanManageHousehold(Role);

    public async Task<bool> HasAccountsAsync(CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext();
        return await db_context.UserAccounts.AnyAsync(cancellation_token);
    }

    public async Task<Result<UserAccountDto>> LoginAsync(
        string username,
        string password,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext();
        var result = await new LoginHandler(db_context, _password_hasher, _clock)
            .HandleAsync(new LoginCommand(username, password), cancellation_token);

        if (result.IsSuccess)
        {
            _current_user = new CurrentUser(result.Value!.Id, result.Value.HouseholdId, result.Value.Role);
        }

        return result;
    }

    public async Task<Result<UserAccountDto>> RegisterAsync(
        string username,
        string? display_name,
        string password,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext();
        var result = await new RegisterUserHandler(db_context, this, _password_hasher, _clock)
            .HandleAsync(new RegisterUserCommand(username, display_name, password), cancellation_token);

        if (result.IsSuccess)
        {
            _current_user = new CurrentUser(result.Value!.Id, result.Value.HouseholdId, result.Value.Role);
        }

        return result;
    }

    /// <summary>
    /// Un administrador crea la cuenta de otra persona con el rol elegido. La
    /// sesión actual no cambia: esa persona entra luego con su usuario y contraseña.
    /// </summary>
    public async Task<Result<UserAccountDto>> CreateAccountAsync(
        string username,
        string? display_name,
        string password,
        UserRole role,
        CancellationToken cancellation_token = default)
    {
        if (_current_user is null)
        {
            return Result<UserAccountDto>.Failure(UserErrors.NotAuthenticated);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new RegisterUserHandler(db_context, this, _password_hasher, _clock)
            .HandleAsync(new RegisterUserCommand(username, display_name, password, role), cancellation_token);
    }

    public async Task<Result> ChangePasswordAsync(
        string current_password,
        string new_password,
        CancellationToken cancellation_token = default)
    {
        if (_current_user is null)
        {
            return Result.Failure(UserErrors.NotAuthenticated);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ChangePasswordHandler(db_context, _current_user, _password_hasher, _clock)
            .HandleAsync(new ChangePasswordCommand(current_password, new_password), cancellation_token);
    }

    public async Task<Result<HouseholdDto>> GetHouseholdAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user?.UserId);
        return await new GetHouseholdHandler(db_context, this)
            .HandleAsync(cancellation_token);
    }

    public async Task<Result<IReadOnlyList<HouseholdMemberDto>>> GetMembersAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user?.UserId);
        return await new ListHouseholdMembersHandler(db_context, _clock)
            .HandleAsync(cancellation_token);
    }

    /// <summary>
    /// Cambia el rol de una cuenta del hogar (solo administradores). Si es la
    /// propia, la sesión toma el rol nuevo enseguida.
    /// </summary>
    public async Task<Result<UserAccountDto>> ChangeRoleAsync(
        Guid user_id,
        UserRole role,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user?.UserId);
        var result = await new ChangeUserRoleHandler(db_context, this, _clock)
            .HandleAsync(new ChangeUserRoleCommand(user_id, role), cancellation_token);
        if (result.IsSuccess && _current_user is not null && user_id == _current_user.UserId)
        {
            _current_user = _current_user with { Role = result.Value!.Role };
        }

        return result;
    }

    /// <summary>
    /// Un administrador cambia el nombre visible o restablece la contraseña de
    /// otra cuenta. El guardado queda en la auditoría a nombre del administrador.
    /// </summary>
    public async Task<Result<UserAccountDto>> UpdateProfileAsync(
        Guid user_id,
        string? display_name,
        string? new_password,
        CancellationToken cancellation_token = default)
    {
        if (_current_user is null)
        {
            return Result<UserAccountDto>.Failure(UserErrors.NotAuthenticated);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new UpdateUserProfileHandler(db_context, this, _password_hasher, _clock)
            .HandleAsync(new UpdateUserProfileCommand(user_id, display_name, new_password), cancellation_token);
    }

    /// <summary>Registros de auditoría del hogar (solo administradores).</summary>
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> ListAuditEntriesAsync(
        ListAuditEntriesQuery query,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user?.UserId);
        return await new ListAuditEntriesHandler(db_context, this)
            .HandleAsync(query, cancellation_token);
    }

    public void Logout()
    {
        _current_user = null;
    }
}
