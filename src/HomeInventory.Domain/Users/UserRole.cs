namespace HomeInventory.Domain.Users;

/// <summary>
/// Rol de una cuenta dentro del hogar. Se guarda como texto; las cuentas
/// anteriores a los roles quedaron como Administrador (migración AddUserRoles).
/// </summary>
public enum UserRole
{
    /// <summary>Todo, más cuentas, roles, respaldos, clave y auditoría.</summary>
    Administrator,

    /// <summary>Consulta y modifica el inventario.</summary>
    Editor,

    /// <summary>Solo consulta; puede cambiar sus preferencias y su contraseña.</summary>
    ReadOnly
}
