using System.Text;
using HomeInventory.Application.Users;

namespace HomeInventory.Api;

/// <summary>
/// Configuración JWT del host. La clave de firma nunca se guarda en el
/// repositorio: el host la obtiene de configuración, DPAPI o variables de entorno.
/// </summary>
public sealed class JwtOptions
{
    public const string section_name = "Jwt";

    public string Issuer { get; init; } = "HomeInventory";

    public string Audience { get; init; } = "HomeInventory.Mobile";

    public string SigningKey { get; init; } = string.Empty;

    public AuthTokenSettings TokenSettings { get; init; } = new();

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Issuer))
        {
            throw new InvalidOperationException("Jwt:Issuer es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(Audience))
        {
            throw new InvalidOperationException("Jwt:Audience es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(SigningKey) ||
            Encoding.UTF8.GetByteCount(SigningKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey debe tener al menos 32 bytes.");
        }

        if (TokenSettings.AccessTokenLifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "Jwt:AccessTokenLifetime debe ser mayor que cero.");
        }

        if (TokenSettings.RefreshTokenLifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "Jwt:RefreshTokenLifetime debe ser mayor que cero.");
        }
    }
}
