using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class MasterKeyManagerTests
{
    [Fact]
    public void GetOrCreateMasterKey_PersistsAndReloadsSameKey()
    {
        var data_directory = CreateTemporaryDirectory();
        try
        {
            var first_manager = new MasterKeyManager(data_directory);
            var first_key = first_manager.GetOrCreateMasterKey();
            var second_key = new MasterKeyManager(data_directory).GetOrCreateMasterKey();

            Assert.Equal(32, first_key.Length);
            Assert.Equal(first_key, second_key);
            Assert.True(File.Exists(first_manager.ProtectedKeyPath));
            Assert.NotEqual(Convert.ToBase64String(first_key), Convert.ToBase64String(File.ReadAllBytes(first_manager.ProtectedKeyPath)));
        }
        finally
        {
            Directory.Delete(data_directory, true);
        }
    }

    [Fact]
    public void ExportAndImportRecoveryKey_RestoresSameKey()
    {
        var first_directory = CreateTemporaryDirectory();
        var second_directory = CreateTemporaryDirectory();
        try
        {
            var recovery_key = new MasterKeyManager(first_directory).ExportRecoveryKey();
            var imported_manager = new MasterKeyManager(second_directory);
            imported_manager.ImportRecoveryKey(recovery_key);

            Assert.Equal(recovery_key, imported_manager.ExportRecoveryKey());
        }
        finally
        {
            Directory.Delete(first_directory, true);
            Directory.Delete(second_directory, true);
        }
    }

    [Fact]
    public void ImportRecoveryKey_InvalidLength_Throws()
    {
        var manager = new MasterKeyManager(CreateTemporaryDirectory());

        Assert.Throws<ArgumentException>(() => manager.ImportRecoveryKey(Convert.ToBase64String([1, 2, 3])));
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"home-inventory-key-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
