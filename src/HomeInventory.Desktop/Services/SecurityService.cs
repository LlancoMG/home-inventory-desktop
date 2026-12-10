using System.Globalization;
using System.IO;
using HomeInventory.Desktop.Data;
using HomeInventory.Infrastructure.Backup;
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
        Backups = new BackupService(database.DataDirectory, Path.GetFileName(database.DatabasePath));
    }

    /// <summary>Respaldos de esta PC: configuración, lista, creación y restauración.</summary>
    public BackupService Backups { get; }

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
                + "\n\nExporta la nueva clave de recuperación: la anterior ya no sirve. Los respaldos anteriores siguen necesitando la clave vieja; se hará un respaldo nuevo enseguida.",
            KeyRotationStatus.RolledBack =>
                $"No se pudo cambiar la clave de cifrado y se volvió a la anterior. Los datos no cambiaron.\n\nDetalle: {outcome.ErrorMessage}",
            _ => null
        };
    }

    /// <summary>
    /// Texto para avisar del resultado de la restauración aplicada al iniciar;
    /// <c>null</c> si no se pidió ninguna.
    /// </summary>
    public static string? DescribeRestore(RestoreOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var safety_text = outcome.SafetyCopyPath is { Length: > 0 } safety_path
            ? $"\n\nLos datos que había antes quedaron copiados en {safety_path}."
            : string.Empty;
        return outcome.Status switch
        {
            RestoreStatus.Restored => $"Se restauró el respaldo {outcome.BackupFileName}.{safety_text}",
            RestoreStatus.Failed =>
                $"No se restauró el respaldo {outcome.BackupFileName}. Los datos actuales no cambiaron.\n\nDetalle: {outcome.ErrorMessage}{safety_text}",
            _ => null
        };
    }

    private MasterKeyRotation CreateRotation() =>
        new(_database.DataDirectory, Path.GetFileName(_database.DatabasePath));
}
