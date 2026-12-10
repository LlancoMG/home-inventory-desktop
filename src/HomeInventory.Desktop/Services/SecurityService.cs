using System.Globalization;
using System.IO;
using HomeInventory.Desktop.Data;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Operaciones de seguridad de la PC (clave maestra, rotación). No contiene
/// reglas de negocio: delega en Infrastructure y la vista solo la llama.
/// </summary>
public sealed class SecurityService
{
    private readonly InventoryDatabase _database;

    public SecurityService(InventoryDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public bool IsKeyRotationPending => CreateRotation().IsPending;

    public void RequestKeyRotation() => CreateRotation().Request();

    public void CancelKeyRotation() => CreateRotation().CancelRequest();

    /// <summary>
    /// Guarda la clave de recuperación en el archivo que eligió el usuario.
    /// Es la única forma de abrir la base y los respaldos en otra PC.
    /// </summary>
    public void ExportRecoveryKey(string destination_path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination_path);

        var recovery_key = new MasterKeyManager(_database.DataDirectory).ExportRecoveryKey();
        var content = string.Join(
            Environment.NewLine,
            "Inventario del Hogar · clave de recuperación",
            $"Exportada: {DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}",
            string.Empty,
            recovery_key,
            string.Empty,
            "Guárdala fuera de esta PC (por ejemplo, impresa o en un gestor de contraseñas).",
            "Quien la tenga puede abrir la base y los respaldos. Si rotas la clave, esta deja de servir.");
        File.WriteAllText(destination_path, content);
    }

    /// <summary>
    /// Texto para avisar al usuario del resultado de la rotación aplicada al
    /// iniciar; <c>null</c> si no se pidió ninguna.
    /// </summary>
    public static string? DescribeKeyRotation(KeyRotationOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        return outcome.Status switch
        {
            KeyRotationStatus.Rotated =>
                $"La clave de cifrado se cambió: se volvieron a cifrar {outcome.ReencryptedPhotoCount} archivos de fotos y la base."
                + (outcome.UnreadablePhotoCount > 0
                    ? $" {outcome.UnreadablePhotoCount} archivos dañados no se pudieron leer y quedaron como estaban."
                    : string.Empty)
                + "\n\nExporta la nueva clave de recuperación: la anterior ya no sirve. Los respaldos anteriores siguen necesitando la clave vieja.",
            KeyRotationStatus.RolledBack =>
                $"No se pudo cambiar la clave de cifrado y se volvió a la anterior. Los datos no cambiaron.\n\nDetalle: {outcome.ErrorMessage}",
            _ => null
        };
    }

    private MasterKeyRotation CreateRotation() =>
        new(_database.DataDirectory, Path.GetFileName(_database.DatabasePath));
}
