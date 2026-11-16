namespace HomeInventory.Application.Users;

public enum PasswordVerificationResult
{
    Failed,
    Success,
    SuccessRehashNeeded
}

/// <summary>
/// Puerto de hash de contraseñas. La implementación concreta vive en
/// Infrastructure para que Application no dependa de criptografía del sistema.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordVerificationResult Verify(string password, string password_hash);
}
