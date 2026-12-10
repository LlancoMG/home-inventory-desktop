using System.Security.Cryptography;

namespace HomeInventory.Infrastructure.Security;

/// <summary>
/// Formato de las fotos cifradas: nonce (12 bytes) + etiqueta (16) + texto
/// cifrado con AES-256-GCM. Lo comparten el almacenamiento de fotos, la
/// rotación de clave y los respaldos.
/// </summary>
public static class PhotoCipher
{
    public const int nonce_size_bytes = 12;
    public const int tag_size_bytes = 16;
    public const int key_size_bytes = 32;

    public static byte[] Encrypt(byte[] plaintext, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ValidateKey(key);

        var nonce = RandomNumberGenerator.GetBytes(nonce_size_bytes);
        var tag = new byte[tag_size_bytes];
        var ciphertext = new byte[plaintext.Length];

        using (var aes_gcm = new AesGcm(key, tag_size_bytes))
        {
            aes_gcm.Encrypt(nonce, plaintext, ciphertext, tag);
        }

        var result = new byte[nonce_size_bytes + tag_size_bytes + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, nonce_size_bytes);
        Buffer.BlockCopy(tag, 0, result, nonce_size_bytes, tag_size_bytes);
        Buffer.BlockCopy(ciphertext, 0, result, nonce_size_bytes + tag_size_bytes, ciphertext.Length);
        return result;
    }

    public static byte[] Decrypt(byte[] encrypted_payload, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(encrypted_payload);
        ValidateKey(key);

        if (encrypted_payload.Length < nonce_size_bytes + tag_size_bytes)
        {
            throw new CryptographicException("El archivo cifrado está corrupto o truncado.");
        }

        var ciphertext_size = encrypted_payload.Length - nonce_size_bytes - tag_size_bytes;
        var nonce = encrypted_payload.AsSpan(0, nonce_size_bytes);
        var tag = encrypted_payload.AsSpan(nonce_size_bytes, tag_size_bytes);
        var ciphertext = encrypted_payload.AsSpan(nonce_size_bytes + tag_size_bytes, ciphertext_size);
        var plaintext = new byte[ciphertext_size];

        using (var aes_gcm = new AesGcm(key, tag_size_bytes))
        {
            aes_gcm.Decrypt(nonce, ciphertext, tag, plaintext);
        }

        return plaintext;
    }

    /// <summary>
    /// GCM autentica el contenido: con otra clave el descifrado falla sin
    /// devolver basura. La rotación lo usa para saber con qué clave quedó
    /// cada archivo después de una interrupción.
    /// </summary>
    public static bool TryDecrypt(byte[] encrypted_payload, byte[] key, out byte[] plaintext)
    {
        try
        {
            plaintext = Decrypt(encrypted_payload, key);
            return true;
        }
        catch (CryptographicException)
        {
            plaintext = [];
            return false;
        }
    }

    /// <summary>
    /// Escribe en un temporal y lo mueve encima del destino: un corte a mitad
    /// de escritura nunca deja un archivo cifrado truncado.
    /// </summary>
    public static async Task WriteAtomicallyAsync(
        string path,
        byte[] content,
        CancellationToken cancellation_token = default)
    {
        var temporary_path = path + ".tmp";
        await File.WriteAllBytesAsync(temporary_path, content, cancellation_token);
        File.Move(temporary_path, path, overwrite: true);
    }

    private static void ValidateKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != key_size_bytes)
        {
            throw new ArgumentException($"La clave de cifrado debe tener exactamente {key_size_bytes} bytes.", nameof(key));
        }
    }
}
