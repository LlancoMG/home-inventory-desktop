using HomeInventory.Infrastructure.Telegram;

namespace HomeInventory.Infrastructure.Assistant;

/// <summary>
/// Cada hogar tiene su propio bot (T-15.04): token, clave de Gemini, chats
/// autorizados, registro y cursor de Telegram viven en una carpeta por hogar.
/// Antes estaban sueltos en la carpeta de datos; <see cref="MoveLegacyFiles"/>
/// los pasa al hogar dueño la primera vez.
/// </summary>
public static class AssistantSettingsPaths
{
    public const string households_folder = "households";
    public const string assistant_folder = "assistant";

    /// <summary>Archivos que usaba el bot único antes de separarlo por hogar.</summary>
    public static IReadOnlyList<string> LegacyFileNames => legacy_file_names;

    private static readonly string[] legacy_file_names =
    [
        // Los nombres de DpapiAssistantSecretStore van escritos: esa clase es solo de
        // Windows y esta también corre en el servidor Linux (una prueba los compara).
        "assistant-telegram.token.dpapi",
        "assistant-gemini.key.dpapi",
        JsonAssistantAccessStore.file_name,
        FileAssistantAuditLog.file_name,
        JsonTelegramUpdateStore.file_name
    ];

    /// <summary>Carpeta del asistente del hogar; se crea si no existe.</summary>
    public static string ForHousehold(string data_directory, Guid household_id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        var directory = Path.Combine(data_directory, households_folder, household_id.ToString("D"), assistant_folder);
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// Mueve los archivos del asistente de la versión anterior (sin hogar) a la
    /// carpeta de <paramref name="household_id"/>. Si el hogar ya tiene el suyo, el
    /// viejo queda donde está: nunca se pisa una configuración por hogar.
    /// </summary>
    /// <returns>Cantidad de archivos movidos.</returns>
    public static int MoveLegacyFiles(string data_directory, Guid household_id)
    {
        if (!legacy_file_names.Any(name => File.Exists(Path.Combine(data_directory, name))))
        {
            return 0;
        }

        var target_directory = ForHousehold(data_directory, household_id);
        var moved = 0;
        foreach (var name in legacy_file_names)
        {
            var source_path = Path.Combine(data_directory, name);
            var target_path = Path.Combine(target_directory, name);
            if (File.Exists(source_path) && !File.Exists(target_path))
            {
                File.Move(source_path, target_path);
                moved++;
            }
        }

        return moved;
    }
}
