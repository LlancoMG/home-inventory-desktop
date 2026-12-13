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
    public const string certificate_file_name = "cloud-ca.crt";

    private static readonly byte[] entropy = Encoding.UTF8.GetBytes("HomeInventory.DataLocation.v1");
    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    public DataLocationStore(string data_directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        var full_directory = Path.GetFullPath(data_directory);
        FilePath = Path.Combine(full_directory, file_name);
        CertificatePath = Path.Combine(full_directory, certificate_file_name);
    }

    public string FilePath { get; }

    /// <summary>Copia propia del certificado de la autoridad (CA) de la nube.</summary>
    public string CertificatePath { get; }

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

        DataLocation? location;
        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), entropy, DataProtectionScope.CurrentUser);
            location = JsonSerializer.Deserialize<DataLocation>(plain, json_options);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            return DataLocation.Local;
        }

        // En modo local se conservan los datos de la nube para precargar el
        // formulario si el usuario vuelve a cambiar; quien lee usa IsCloud.
        return location is null ? DataLocation.Local : AdoptExternalCertificate(location);
    }

    public void Save(DataLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        location = WithOwnCertificateCopy(location);
        var plain = JsonSerializer.SerializeToUtf8Bytes(location, json_options);
        var protected_bytes = ProtectedData.Protect(plain, entropy, DataProtectionScope.CurrentUser);
        var temporary_path = FilePath + ".tmp";
        File.WriteAllBytes(temporary_path, protected_bytes);
        File.Move(temporary_path, FilePath, overwrite: true);
    }

    /// <summary>
    /// El certificado elegido se copia a la carpeta de datos y se guarda esa ruta:
    /// si el usuario mueve o borra el original, la conexión con la nube sigue
    /// funcionando. Si el original no existe, la ruta queda como estaba y el inicio
    /// avisa que falta el certificado.
    /// </summary>
    private DataLocation WithOwnCertificateCopy(DataLocation location)
    {
        var source_path = location.Cloud?.RootCertificatePath;
        if (string.IsNullOrWhiteSpace(source_path))
        {
            return location;
        }

        var full_source_path = Path.GetFullPath(source_path);
        if (string.Equals(full_source_path, CertificatePath, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(full_source_path))
        {
            return location;
        }

        var temporary_path = CertificatePath + ".tmp";
        File.Copy(full_source_path, temporary_path, overwrite: true);
        File.Move(temporary_path, CertificatePath, overwrite: true);
        return location with { Cloud = location.Cloud! with { RootCertificatePath = CertificatePath } };
    }

    /// <summary>
    /// Instalaciones guardadas antes de la copia propia: si el certificado sigue en
    /// su lugar original, se copia ahora. Un fallo al copiar no impide abrir la app.
    /// </summary>
    private DataLocation AdoptExternalCertificate(DataLocation location)
    {
        try
        {
            var adopted = WithOwnCertificateCopy(location);
            if (!ReferenceEquals(adopted, location))
            {
                Save(adopted);
            }

            return adopted;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return location;
        }
    }
}
