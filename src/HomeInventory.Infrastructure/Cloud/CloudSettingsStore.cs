using System.Data.Common;
using System.Text;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Ajustes compartidos entre la PC y el servidor en la tabla <c>app_settings</c>
/// de PostgreSQL. Los valores secretos se guardan cifrados con la clave de
/// datos de la nube (AES-GCM); la base nunca ve la clave.
/// </summary>
public sealed class CloudSettingsStore
{
    public const string key_check = "cloud.key_check";
    public const string server_household_key = "server.household_id";

    private const string key_check_plaintext = "home-inventory-cloud-key";

    /// <summary>Claves del asistente de la versión con un solo bot, antes de separarlo por hogar.</summary>
    private static readonly string[] legacy_assistant_keys =
    [
        CloudAssistantSecretStore.telegram_key,
        CloudAssistantSecretStore.gemini_key,
        CloudAssistantAccessStore.access_key
    ];

    private readonly Func<DbConnection> _connection_factory;
    private readonly byte[] _data_key;
    private readonly string _key_prefix;

    public CloudSettingsStore(Func<DbConnection> connection_factory, byte[] data_key)
        : this(connection_factory, data_key, string.Empty)
    {
    }

    private CloudSettingsStore(Func<DbConnection> connection_factory, byte[] data_key, string key_prefix)
    {
        _connection_factory = connection_factory ?? throw new ArgumentNullException(nameof(connection_factory));
        _data_key = data_key ?? throw new ArgumentNullException(nameof(data_key));
        _key_prefix = key_prefix;
    }

    /// <summary>
    /// Ajustes de un hogar (T-15.04): cada hogar tiene su propio bot, así que sus
    /// claves llevan el prefijo del hogar y un hogar no ve las de otro.
    /// </summary>
    public CloudSettingsStore ForHousehold(Guid household_id) =>
        new(_connection_factory, _data_key, HouseholdPrefix(household_id));

    public static string HouseholdPrefix(Guid household_id) => $"household/{household_id:D}/";

    public async Task<string?> GetAsync(string key, CancellationToken cancellation_token = default)
    {
        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellation_token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM app_settings WHERE key = @key;";
        AddParameter(command, "@key", _key_prefix + key);
        return await command.ExecuteScalarAsync(cancellation_token) as string;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellation_token = default)
    {
        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellation_token);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO app_settings (key, value, updated_at_utc) VALUES (@key, @value, now())
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at_utc = now();
            """;
        AddParameter(command, "@key", _key_prefix + key);
        AddParameter(command, "@value", value);
        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    public async Task DeleteAsync(string key, CancellationToken cancellation_token = default)
    {
        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellation_token);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM app_settings WHERE key = @key;";
        AddParameter(command, "@key", _key_prefix + key);
        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    /// <summary>
    /// Marca de cambios de un grupo de claves (por ejemplo «assistant.»). El
    /// servidor la consulta para saber si debe recargar el asistente.
    /// </summary>
    public async Task<string> GetVersionAsync(string key_prefix, CancellationToken cancellation_token = default)
    {
        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellation_token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) || ':' || coalesce(max(updated_at_utc)::text, '') FROM app_settings WHERE key LIKE @prefix;";
        AddParameter(command, "@prefix", _key_prefix + key_prefix + "%");
        return (await command.ExecuteScalarAsync(cancellation_token))?.ToString() ?? string.Empty;
    }

    public async Task<string?> GetSecretAsync(string key, CancellationToken cancellation_token = default)
    {
        var stored = await GetAsync(key, cancellation_token);
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        try
        {
            return PhotoCipher.TryDecrypt(Convert.FromBase64String(stored), _data_key, out var plain)
                ? Encoding.UTF8.GetString(plain)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public Task SetSecretAsync(string key, string value, CancellationToken cancellation_token = default) =>
        SetAsync(key, Convert.ToBase64String(PhotoCipher.Encrypt(Encoding.UTF8.GetBytes(value), _data_key)), cancellation_token);

    /// <summary>
    /// Comprueba que la clave de datos sea la misma que ya usa la base. La primera
    /// conexión deja la marca; las siguientes deben poder descifrarla.
    /// </summary>
    public async Task<bool> VerifyOrInitializeKeyAsync(CancellationToken cancellation_token = default)
    {
        var stored = await GetAsync(key_check, cancellation_token);
        if (stored is null)
        {
            await SetSecretAsync(key_check, key_check_plaintext, cancellation_token);
            return true;
        }

        return await GetSecretAsync(key_check, cancellation_token) == key_check_plaintext;
    }

    /// <summary>
    /// Pasa los ajustes del asistente de la versión con un solo bot al hogar que lo
    /// usaba (<see cref="server_household_key"/>). No pisa ajustes ya separados.
    /// El código de vinculación pendiente se descarta: vence a los 10 minutos.
    /// </summary>
    public async Task MoveLegacyAssistantSettingsAsync(CancellationToken cancellation_token = default)
    {
        if (_key_prefix.Length > 0)
        {
            throw new InvalidOperationException("La migración se hace sobre los ajustes generales, no los de un hogar.");
        }

        await DeleteAsync(CloudAssistantPairingStore.pairing_key, cancellation_token);
        if (!Guid.TryParse(await GetAsync(server_household_key, cancellation_token), out var household_id))
        {
            return;
        }

        var household = ForHousehold(household_id);
        foreach (var key in legacy_assistant_keys)
        {
            // El valor se copia tal cual (cifrado o no): la clave de datos es la misma.
            if (await GetAsync(key, cancellation_token) is not { } value)
            {
                continue;
            }

            // Si el hogar ya tiene el suyo, el viejo queda donde está: no se borra nada sin copiarlo.
            if (await household.GetAsync(key, cancellation_token) is null)
            {
                await household.SetAsync(key, value, cancellation_token);
                await DeleteAsync(key, cancellation_token);
            }
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
