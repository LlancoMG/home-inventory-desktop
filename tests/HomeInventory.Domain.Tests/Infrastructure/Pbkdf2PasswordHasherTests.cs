using System.Security.Cryptography;
using HomeInventory.Application.Users;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_And_Verify_RoundTrip()
    {
        var hash = _hasher.Hash("Password1");

        Assert.StartsWith("pbkdf2-sha256$210000$", hash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.Verify("Password1", hash));
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.Verify("WrongPassword1", hash));
    }

    [Fact]
    public void Hash_UsesRandomSalt()
    {
        var first_hash = _hasher.Hash("Password1");
        var second_hash = _hasher.Hash("Password1");

        Assert.NotEqual(first_hash, second_hash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.Verify("Password1", first_hash));
        Assert.Equal(PasswordVerificationResult.Success, _hasher.Verify("Password1", second_hash));
    }

    [Fact]
    public void Verify_WithOldIterations_RequestsRehash()
    {
        const string password = "Password1";
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            1_000,
            HashAlgorithmName.SHA256,
            32);
        var hash = $"pbkdf2-sha256$1000${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, _hasher.Verify(password, hash));
    }

    [Theory]
    [InlineData("")]
    [InlineData("texto-plano")]
    [InlineData("pbkdf2-sha256$0$c2FsdA==$aGFzaA==")]
    [InlineData("pbkdf2-sha256$210000$no-es-base64$no-es-base64")]
    [InlineData("otro$210000$c2FsdA==$aGFzaA==")]
    public void Verify_WithInvalidFormat_Fails(string password_hash)
    {
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.Verify("Password1", password_hash));
    }

    [Fact]
    public void Hash_WithNullPassword_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _hasher.Hash(null!));
    }
}
