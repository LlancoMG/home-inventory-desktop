using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HomeInventory.Infrastructure.Cloud;

public enum DataLocationMode
{
    Local,
    Cloud
}

/// <summary>
/// Dónde están los datos de esta PC. En modo nube incluye la conexión y el hogar
/// que se abre al iniciar.
/// </summary>
public sealed record DataLocation(
    DataLocationMode Mode,
    CloudConnectionSettings? Cloud = null,
    Guid? CloudHouseholdId = null)
{
    public static readonly DataLocation Local = new(DataLocationMode.Local);

    public bool IsCloud => Mode == DataLocationMode.Cloud && Cloud is not null && CloudHouseholdId is { } id && id != Guid.Empty;
}

/// <summary>
/// Guarda la ubicación de los datos protegida con DPAPI (perfil de Windows), porque
/// contiene la contraseña de PostgreSQL y la clave de datos de la nube.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DataLocationStore
{
    public const string file_name = "data-location.dpapi";

    private static readonly byte[] entropy = Encoding.UTF8.GetBytes("HomeInventory.DataLocation.v1");
    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    public DataLocationStore(string data_directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        FilePath = Path.Combine(Path.GetFullPath(data_directory), file_name);
    }

    public string FilePath { get; }

    /// <summary>
    /// Sin archivo, o si no se puede leer, la app usa la base local: nunca se
    /// queda sin abrir por un perfil dañado.
    /// </summary>
    public DataLocation Load()
    {
        if (!File.Exists(FilePath))
        {
            return DataLocation.Local;
        }

        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), entropy, DataProtectionScope.CurrentUser);
            var location = JsonSerializer.Deserialize<DataLocation>(plain, json_options);
            // En modo local se conservan los datos de la nube para precargar el
            // formulario si el usuario vuelve a cambiar; quien lee usa IsCloud.
            return location ?? DataLocation.Local;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            return DataLocation.Local;
        }
    }

    public void Save(DataLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var plain = JsonSerializer.SerializeToUtf8Bytes(location, json_options);
        var protected_bytes = ProtectedData.Protect(plain, entropy, DataProtectionScope.CurrentUser);
        var temporary_path = FilePath + ".tmp";
        File.WriteAllBytes(temporary_path, protected_bytes);
        File.Move(temporary_path, FilePath, overwrite: true);
    }
}
