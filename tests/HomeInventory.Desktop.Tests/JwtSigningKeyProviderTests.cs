using System.IO;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class JwtSigningKeyProviderTests
{
    [Fact]
    public void GetOrCreateSigningKey_IsStableAndProtected()
    {
        var data_directory = CreateTemporaryDirectory();
        try
        {
            var provider = new JwtSigningKeyProvider(data_directory);
            var first_key = provider.GetOrCreateSigningKey();
            var second_key = new JwtSigningKeyProvider(data_directory)
                .GetOrCreateSigningKey();

            Assert.Equal(first_key, second_key);
            var raw_key = Convert.FromBase64String(first_key);
            Assert.True(raw_key.Length >= 32);
            Assert.True(File.Exists(provider.KeyPath));

            var stored_bytes = File.ReadAllBytes(provider.KeyPath);
            Assert.False(stored_bytes.AsSpan().IndexOf(raw_key) >= 0);
        }
        finally
        {
            DeleteTemporaryDirectory(data_directory);
        }
    }

    [Fact]
    public void GetOrCreateSigningKey_UsesADifferentKeyPerDirectory()
    {
        var first_directory = CreateTemporaryDirectory();
        var second_directory = CreateTemporaryDirectory();
        try
        {
            var first_key = new JwtSigningKeyProvider(first_directory).GetOrCreateSigningKey();
            var second_key = new JwtSigningKeyProvider(second_directory).GetOrCreateSigningKey();

            Assert.NotEqual(first_key, second_key);
        }
        finally
        {
            DeleteTemporaryDirectory(first_directory);
            DeleteTemporaryDirectory(second_directory);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "home-inventory-jwt-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void DeleteTemporaryDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
