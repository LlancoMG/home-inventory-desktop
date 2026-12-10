using HomeInventory.Domain.Users;

namespace HomeInventory.Application.Common;

public interface ICurrentUser
{
    Guid UserId { get; }

    Guid HouseholdId { get; }

    /// <summary>
    /// Rol de la sesión. Sin cuenta (procesos internos, pruebas) se comporta
    /// como Administrador; la sesión real informa el rol de la cuenta.
    /// </summary>
    UserRole Role => UserRole.Administrator;
}

public sealed record CurrentUser(
    Guid UserId,
    Guid HouseholdId,
    UserRole Role = UserRole.Administrator) : ICurrentUser;
