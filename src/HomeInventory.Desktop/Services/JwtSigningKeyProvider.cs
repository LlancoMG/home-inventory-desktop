using System.IO;
using System.Security.Cryptography;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Mantiene una clave de firma JWT estable por instalación. La clave se genera
/// una vez y se protege con DPAPI en el ámbito del usuario actual, igual que la
/// clave maestra de la base; nunca se guarda en texto plano ni en el repositorio.
/// </summary>
public sealed class JwtSigningKeyProvider
{
    private const int key_size_bytes = 64;
    private const string key_file_name = "jwt-signing.key.dpapi";

    private readonly string _key_path;

    public JwtSigningKeyProvider(string data_directory)
    {
        if (string.IsNullOrWhiteSpace(data_directory))
        {
            throw new ArgumentException("La carpeta de datos es obligatoria.", nameof(data_directory));
        }

        _key_path = Path.Combine(data_directory, key_file_name);
    }

    public string KeyPath => _key_path;

    public string GetOrCreateSigningKey()
    {
        if (File.Exists(_key_path))
        {
            return Convert.ToBase64String(Unprotect(File.ReadAllBytes(_key_path)));
        }

        var signing_key = RandomNumberGenerator.GetBytes(key_size_bytes);
        try
        {
            PersistProtectedKey(signing_key);
            return Convert.ToBase64String(signing_key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(signing_key);
        }
    }

    private void PersistProtectedKey(byte[] signing_key)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_key_path)!);
        var protected_key = ProtectedData.Protect(
            signing_key,
            optionalEntropy: null,
            DataProtectionScope.CurrentUser);
        try
        {
            File.WriteAllBytes(_key_path, protected_key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protected_key);
        }
    }

    private static byte[] Unprotect(byte[] protected_key)
    {
        var signing_key = ProtectedData.Unprotect(
            protected_key,
            optionalEntropy: null,
            DataProtectionScope.CurrentUser);
        if (signing_key.Length != key_size_bytes)
        {
            CryptographicOperations.ZeroMemory(signing_key);
            throw new CryptographicException("La clave de firma protegida no tiene el tamaño esperado.");
        }

        return signing_key;
    }
}
