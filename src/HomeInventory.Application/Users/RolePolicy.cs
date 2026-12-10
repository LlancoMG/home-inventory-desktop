using HomeInventory.Application.Common;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Users;

namespace HomeInventory.Application.Users;

/// <summary>
/// Qué puede hacer cada rol. La persistencia aplica <see cref="CanWrite"/> a
/// todo cambio guardado, así ningún caso de uso (ni el asistente) puede
/// saltarse el rol; los casos de uso de administración piden además
/// <see cref="CanManageHousehold"/>.
/// </summary>
public static class RolePolicy
{
    public static readonly Error ReadOnlyForbidden = new(
        "Auth.ReadOnly",
        "Tu cuenta es de solo lectura: puedes consultar el inventario pero no modificarlo.",
        ErrorType.Unauthorized);

    public static readonly Error AdministratorRequired = new(
        "Auth.AdministratorRequired",
        "Solo un administrador del hogar puede hacer esto.",
        ErrorType.Unauthorized);

    // Lo que una cuenta de solo lectura sí guarda: sus preferencias, el
    // estado de sus avisos y los datos de su propia cuenta (inicio de sesión,
    // contraseña). Los casos de uso impiden tocar cuentas ajenas.
    private static readonly HashSet<Type> read_only_writable_types =
    [
        typeof(UserPreference),
        typeof(Notification),
        typeof(UserAccount)
    ];

    public static bool CanEditInventory(UserRole role) =>
        role is UserRole.Administrator or UserRole.Editor;

    public static bool CanManageHousehold(UserRole role) =>
        role == UserRole.Administrator;

    public static bool CanWrite(UserRole role, Type entity_type)
    {
        ArgumentNullException.ThrowIfNull(entity_type);
        return CanEditInventory(role) || read_only_writable_types.Contains(entity_type);
    }

    public static string DisplayName(UserRole role) => role switch
    {
        UserRole.Administrator => "Administrador",
        UserRole.Editor => "Editor",
        UserRole.ReadOnly => "Solo lectura",
        _ => role.ToString()
    };
}

/// <summary>
/// Se lanza al guardar un cambio que el rol de la sesión no permite. La
/// interfaz ya oculta esas acciones: llegar acá es inesperado.
/// </summary>
public sealed class ForbiddenOperationException(string message) : InvalidOperationException(message);
