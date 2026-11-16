using System.Security.Cryptography;
using HomeInventory.Application.Users;

namespace HomeInventory.Infrastructure.Security;

/// <summary>
/// Hash de contraseñas con PBKDF2-HMAC-SHA256 y sal aleatoria. El formato
/// versionado permite migrar iteraciones sin perder las cuentas existentes.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string algorithm = "pbkdf2-sha256";
    private const int iterations = 210_000;
    private const int salt_size_bytes = 16;
    private const int key_size_bytes = 32;

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(salt_size_bytes);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            key_size_bytes);

        return string.Join(
            '$',
            algorithm,
            iterations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(key));
    }

    public PasswordVerificationResult Verify(string password, string password_hash)
    {
        if (string.IsNullOrWhiteSpace(password_hash))
        {
            return PasswordVerificationResult.Failed;
        }

        var parts = password_hash.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], algorithm, StringComparison.Ordinal))
        {
            return PasswordVerificationResult.Failed;
        }

        if (!int.TryParse(
                parts[1],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var stored_iterations)
            || stored_iterations <= 0)
        {
            return PasswordVerificationResult.Failed;
        }

        byte[] salt;
        byte[] expected_key;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected_key = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return PasswordVerificationResult.Failed;
        }

        if (salt.Length == 0 || expected_key.Length == 0)
        {
            return PasswordVerificationResult.Failed;
        }

        var actual_key = Rfc2898DeriveBytes.Pbkdf2(
            password ?? string.Empty,
            salt,
            stored_iterations,
            HashAlgorithmName.SHA256,
            expected_key.Length);

        if (!CryptographicOperations.FixedTimeEquals(actual_key, expected_key))
        {
            return PasswordVerificationResult.Failed;
        }

        return stored_iterations == iterations && expected_key.Length == key_size_bytes
            ? PasswordVerificationResult.Success
            : PasswordVerificationResult.SuccessRehashNeeded;
    }
}
