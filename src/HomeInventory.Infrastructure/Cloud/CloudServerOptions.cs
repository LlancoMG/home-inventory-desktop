using System.Globalization;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Configuración del servidor Docker (T-15.03), leída de variables de entorno.
/// Las contraseñas y la clave de datos llegan como Docker secrets (archivos en
/// <c>/run/secrets</c>), nunca como variables ni en la imagen.
/// </summary>
public sealed record CloudServerOptions(CloudConnectionSettings Connection, string DataDirectory)
{
    public const string host_variable = "HI_DB_HOST";
    public const string port_variable = "HI_DB_PORT";
    public const string database_variable = "HI_DB_NAME";
    public const string user_variable = "HI_DB_USER";
    public const string password_file_variable = "HI_DB_PASSWORD_FILE";
    public const string data_key_file_variable = "HI_DATA_KEY_FILE";
    public const string data_directory_variable = "HI_DATA_DIR";
    public const string require_tls_variable = "HI_DB_REQUIRE_TLS";

    public const string default_password_file = "/run/secrets/postgres_password";
    public const string default_data_key_file = "/run/secrets/data_key";
    public const string default_data_directory = "/data";

    public static Result<CloudServerOptions> Load(Func<string, string?> get_variable, Func<string, string?> read_file)
    {
        ArgumentNullException.ThrowIfNull(get_variable);
        ArgumentNullException.ThrowIfNull(read_file);

        var port_text = get_variable(port_variable);
        var port = CloudConnectionSettings.default_port;
        if (!string.IsNullOrWhiteSpace(port_text) &&
            !int.TryParse(port_text, NumberStyles.None, CultureInfo.InvariantCulture, out port))
        {
            return Result<CloudServerOptions>.Failure(CloudErrors.InvalidPort);
        }

        var password = read_file(get_variable(password_file_variable) ?? default_password_file)?.Trim();
        var data_key = read_file(get_variable(data_key_file_variable) ?? default_data_key_file)?.Trim();
        var connection = new CloudConnectionSettings(
            get_variable(host_variable) ?? "postgres",
            port,
            get_variable(database_variable) ?? CloudConnectionSettings.default_database,
            get_variable(user_variable) ?? CloudConnectionSettings.default_username,
            password ?? string.Empty,
            data_key ?? string.Empty,
            RootCertificatePath: null,
            // Dentro de la red de Docker la base no sale a internet: TLS opcional.
            RequireTls: string.Equals(get_variable(require_tls_variable), "true", StringComparison.OrdinalIgnoreCase));

        var validation = connection.Validate();
        return validation.IsFailure
            ? Result<CloudServerOptions>.Failure(validation.Error!)
            : Result<CloudServerOptions>.Success(new CloudServerOptions(
                connection,
                get_variable(data_directory_variable) ?? default_data_directory));
    }

    public static string? ReadFileOrNull(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : null;
}
