using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace HomeInventory.Infrastructure.Security;

[SupportedOSPlatform("windows")]
public sealed class MasterKeyManager
{
    private const int master_key_size = 32;
    private readonly string _protected_key_path;

    public MasterKeyManager(string data_directory)
    {
        if (string.IsNullOrWhiteSpace(data_directory))
        {
            throw new ArgumentException("La carpeta de datos es obligatoria.", nameof(data_directory));
        }

        _protected_key_path = Path.Combine(data_directory, "master.key.dpapi");
    }

    public string ProtectedKeyPath => _protected_key_path;

    public byte[] GetOrCreateMasterKey()
    {
        if (File.Exists(_protected_key_path))
        {
            return Unprotect(File.ReadAllBytes(_protected_key_path));
        }

        var master_key = RandomNumberGenerator.GetBytes(master_key_size);
        PersistProtectedKey(master_key);
        return master_key;
    }

    public string ExportRecoveryKey()
    {
        var master_key = GetOrCreateMasterKey();
        return Convert.ToBase64String(master_key);
    }

    public void ImportRecoveryKey(string recovery_key)
    {
        if (string.IsNullOrWhiteSpace(recovery_key))
        {
            throw new ArgumentException("La clave de recuperación es obligatoria.", nameof(recovery_key));
        }

        byte[] master_key;
        try
        {
            master_key = Convert.FromBase64String(recovery_key);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("La clave de recuperación no tiene un formato válido.", nameof(recovery_key), exception);
        }

        if (master_key.Length != master_key_size)
        {
            throw new ArgumentException("La clave de recuperación no tiene el tamaño esperado.", nameof(recovery_key));
        }

        PersistProtectedKey(master_key);
        CryptographicOperations.ZeroMemory(master_key);
    }

    public bool HasMasterKey => File.Exists(_protected_key_path);

    /// <summary>
    /// Reemplaza la clave guardada. La usa la rotación cuando la base y las
    /// fotos ya quedaron cifradas con la clave nueva.
    /// </summary>
    public void SaveMasterKey(byte[] master_key)
    {
        ArgumentNullException.ThrowIfNull(master_key);
        if (master_key.Length != master_key_size)
        {
            throw new ArgumentException("La clave maestra no tiene el tamaño esperado.", nameof(master_key));
        }

        PersistProtectedKey(master_key);
    }

    private void PersistProtectedKey(byte[] master_key)
    {
        var directory = Path.GetDirectoryName(_protected_key_path)!;
        Directory.CreateDirectory(directory);
        var protected_key = ProtectedData.Protect(master_key, null, DataProtectionScope.CurrentUser);
        // Temporal y reemplazo: un corte nunca deja la clave a medio escribir.
        var temporary_path = _protected_key_path + ".tmp";
        File.WriteAllBytes(temporary_path, protected_key);
        File.Move(temporary_path, _protected_key_path, overwrite: true);
        CryptographicOperations.ZeroMemory(protected_key);
    }

    private static byte[] Unprotect(byte[] protected_key)
    {
        var master_key = ProtectedData.Unprotect(protected_key, null, DataProtectionScope.CurrentUser);
        if (master_key.Length != master_key_size)
        {
            CryptographicOperations.ZeroMemory(master_key);
            throw new CryptographicException("La clave protegida no tiene el tamaño esperado.");
        }

        return master_key;
    }
}
