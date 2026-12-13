using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Security;
using Npgsql;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Datos para conectarse a PostgreSQL en la nube (T-15.03). La conexión
/// pública va siempre cifrada con TLS; si se indica el certificado de la
/// autoridad (CA) del servidor, además se verifica la identidad del host.
/// </summary>
public sealed record CloudConnectionSettings(
    string Host,
    int Port,
    string Database,
    string Username,
    string Password,
    string DataKeyBase64,
    string? RootCertificatePath = null,
    bool RequireTls = true)
{
    public const int default_port = 5432;
    public const string default_database = "home_inventory";
    public const string default_username = "home_inventory";

    /// <summary>Clave AES-256 de los datos cifrados en la nube (fotos y secretos).</summary>
    public byte[] DataKey => Convert.FromBase64String(DataKeyBase64);

    public static string GenerateDataKey() =>
        Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(PhotoCipher.key_size_bytes));

    public Result Validate()
    {
        if (string.IsNullOrWhiteSpace(Host) || Host.Any(char.IsWhiteSpace))
        {
            return Result.Failure(CloudErrors.InvalidHost);
        }

        if (Port is < 1 or > 65535)
        {
            return Result.Failure(CloudErrors.InvalidPort);
        }

        if (string.IsNullOrWhiteSpace(Database) || string.IsNullOrWhiteSpace(Username))
        {
            return Result.Failure(CloudErrors.MissingDatabase);
        }

        if (string.IsNullOrEmpty(Password))
        {
            return Result.Failure(CloudErrors.MissingPassword);
        }

        if (!IsValidDataKey(DataKeyBase64))
        {
            return Result.Failure(CloudErrors.InvalidDataKey);
        }

        if (!string.IsNullOrWhiteSpace(RootCertificatePath) && !File.Exists(RootCertificatePath))
        {
            return Result.Failure(CloudErrors.CertificateNotFound);
        }

        return Result.Success();
    }

    public string BuildConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Host.Trim(),
            Port = Port,
            Database = Database.Trim(),
            Username = Username.Trim(),
            Password = Password,
            Timeout = 15,
            CommandTimeout = 60,
            ApplicationName = "HomeInventory"
        };

        if (!RequireTls)
        {
            // Solo dentro de la red interna de Docker (servidor → base).
            builder.SslMode = SslMode.Disable;
        }
        else if (!string.IsNullOrWhiteSpace(RootCertificatePath))
        {
            builder.SslMode = SslMode.VerifyFull;
            builder.RootCertificate = RootCertificatePath;
        }
        else
        {
            builder.SslMode = SslMode.Require;
        }

        return builder.ConnectionString;
    }

    public static bool IsValidDataKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var buffer = new byte[PhotoCipher.key_size_bytes + 8];
        return Convert.TryFromBase64String(value.Trim(), buffer, out var written) &&
               written == PhotoCipher.key_size_bytes;
    }

    /// <summary>Texto sin la contraseña ni la clave, para mostrar o registrar.</summary>
    public override string ToString() => $"{Username}@{Host}:{Port}/{Database}";
}

public static class CloudErrors
{
    public static readonly Error InvalidHost = new("Cloud.invalid_host", "Escribe la dirección del servidor (nombre o IP), sin espacios.", ErrorType.Validation);
    public static readonly Error InvalidPort = new("Cloud.invalid_port", "El puerto debe estar entre 1 y 65535.", ErrorType.Validation);
    public static readonly Error MissingDatabase = new("Cloud.missing_database", "Faltan el nombre de la base o el usuario.", ErrorType.Validation);
    public static readonly Error MissingPassword = new("Cloud.missing_password", "Falta la contraseña de PostgreSQL.", ErrorType.Validation);
    public static readonly Error InvalidDataKey = new("Cloud.invalid_data_key", "La clave de datos debe ser la del archivo de secretos del servidor (32 bytes en Base64).", ErrorType.Validation);
    public static readonly Error CertificateNotFound = new("Cloud.certificate_not_found", "No se encontró el archivo del certificado de la autoridad (CA).", ErrorType.Validation);
    public static Error CertificateMissingAt(string certificate_path) => new(
        CertificateNotFound.Code,
        $"No se encontró el certificado de la autoridad (CA) en «{certificate_path}». Vuelve a copiar ahí el archivo ca.crt del servidor (carpeta deploy/server/certs) y reintenta.",
        ErrorType.Validation);
    public static readonly Error ConnectionFailed = new("Cloud.connection_failed", "No se pudo conectar con PostgreSQL. Revisa la dirección, el puerto, el usuario, la contraseña y el certificado.", ErrorType.Unavailable);
    public static readonly Error WrongDataKey = new("Cloud.wrong_data_key", "La clave de datos no coincide con la que ya usa esta base en la nube.", ErrorType.Conflict);
    public static readonly Error TargetNotEmpty = new("Cloud.target_not_empty", "La base de destino ya tiene datos.", ErrorType.Conflict);
    public static readonly Error MigrationFailed = new("Cloud.migration_failed", "La migración de datos no se completó. Los datos de origen no se modificaron.", ErrorType.Unavailable);
}

/// <summary>La nube está elegida como ubicación de los datos pero no responde.</summary>
public sealed class CloudUnavailableException : Exception
{
    public CloudUnavailableException()
    {
    }

    public CloudUnavailableException(string message) : base(message)
    {
    }

    public CloudUnavailableException(string message, Exception inner_exception) : base(message, inner_exception)
    {
    }
}
