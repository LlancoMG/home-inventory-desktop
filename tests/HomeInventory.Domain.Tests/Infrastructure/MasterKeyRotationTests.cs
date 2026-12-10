using System.Security.Cryptography;
using HomeInventory.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class MasterKeyRotationTests : IDisposable
{
    private readonly string _data_directory;
    private readonly string _database_path;

    static MasterKeyRotationTests()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    public MasterKeyRotationTests()
    {
        _data_directory = Path.Combine(Path.GetTempPath(), $"home-inventory-rotation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data_directory);
        _database_path = Path.Combine(_data_directory, "inventory.db");
    }

    [Fact]
    public async Task RunPendingAsync_WithoutRequest_DoesNothing()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();

        var outcome = await new MasterKeyRotation(_data_directory).RunPendingAsync();

        Assert.Equal(KeyRotationStatus.NotRequested, outcome.Status);
        Assert.Equal(old_key, new MasterKeyManager(_data_directory).GetOrCreateMasterKey());
    }

    [Fact]
    public async Task RunPendingAsync_RequestWithoutKey_CancelsRequest()
    {
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();

        var outcome = await rotation.RunPendingAsync();

        Assert.Equal(KeyRotationStatus.NotRequested, outcome.Status);
        Assert.False(rotation.IsPending);
        Assert.False(new MasterKeyManager(_data_directory).HasMasterKey);
    }

    [Fact]
    public async Task RunPendingAsync_Requested_RotatesDatabasePhotosAndKey()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(old_key, "Leche");
        var photo_path = WritePhoto("foto", [1, 2, 3, 4], old_key);
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();
        Assert.True(rotation.IsPending);

        var outcome = await rotation.RunPendingAsync();

        var new_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        Assert.Equal(KeyRotationStatus.Rotated, outcome.Status);
        Assert.Equal(1, outcome.ReencryptedPhotoCount);
        Assert.NotEqual(old_key, new_key);
        Assert.False(rotation.IsPending);
        Assert.False(Directory.Exists(Path.Combine(_data_directory, MasterKeyRotation.work_directory_name)));
        Assert.Equal([1, 2, 3, 4], PhotoCipher.Decrypt(File.ReadAllBytes(photo_path), new_key));
        Assert.False(PhotoCipher.TryDecrypt(File.ReadAllBytes(photo_path), old_key, out _));
        Assert.True(MasterKeyRotation.CanOpenDatabase(_database_path, new_key));
        Assert.False(MasterKeyRotation.CanOpenDatabase(_database_path, old_key));
        Assert.Equal("Leche", ReadName(new_key));
    }

    [Fact]
    public async Task RunPendingAsync_AfterInterruption_ResumesWithoutLosingPhotos()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(old_key, "Arroz");
        var first_photo = WritePhoto("primera", [10, 20], old_key);
        var second_photo = WritePhoto("segunda", [30, 40], old_key);
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();
        rotation.Prepare();

        // Simula un corte después de volver a cifrar solo una de las fotos.
        var prepared_new_key = new MasterKeyManager(
            Path.Combine(_data_directory, MasterKeyRotation.work_directory_name, "new")).GetOrCreateMasterKey();
        File.WriteAllBytes(first_photo, PhotoCipher.Encrypt([10, 20], prepared_new_key));

        var outcome = await new MasterKeyRotation(_data_directory).RunPendingAsync();

        var new_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        Assert.Equal(KeyRotationStatus.Rotated, outcome.Status);
        Assert.Equal(2, outcome.ReencryptedPhotoCount);
        Assert.Equal(prepared_new_key, new_key);
        Assert.Equal([10, 20], PhotoCipher.Decrypt(File.ReadAllBytes(first_photo), new_key));
        Assert.Equal([30, 40], PhotoCipher.Decrypt(File.ReadAllBytes(second_photo), new_key));
        Assert.Equal("Arroz", ReadName(new_key));
    }

    [Fact]
    public async Task RunPendingAsync_PreparationCutShort_DiscardsItAndRotates()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(old_key, "Fideos");
        Directory.CreateDirectory(Path.Combine(_data_directory, MasterKeyRotation.work_directory_name, "new"));
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();

        var outcome = await rotation.RunPendingAsync();

        Assert.Equal(KeyRotationStatus.Rotated, outcome.Status);
        Assert.Equal("Fideos", ReadName(new MasterKeyManager(_data_directory).GetOrCreateMasterKey()));
    }

    [Fact]
    public async Task RunPendingAsync_DatabaseFails_RollsBackToOldKey()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        File.WriteAllBytes(_database_path, RandomNumberGenerator.GetBytes(4096));
        var photo_path = WritePhoto("foto", [7, 8, 9], old_key);
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();

        var outcome = await rotation.RunPendingAsync();

        Assert.Equal(KeyRotationStatus.RolledBack, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.ErrorMessage));
        Assert.Equal(old_key, new MasterKeyManager(_data_directory).GetOrCreateMasterKey());
        Assert.Equal([7, 8, 9], PhotoCipher.Decrypt(File.ReadAllBytes(photo_path), old_key));
        Assert.False(rotation.IsPending);
    }

    [Fact]
    public async Task RunPendingAsync_UnreadablePhoto_IsCountedAndLeftAsIs()
    {
        var old_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(old_key, "Sal");
        var damaged_path = Path.Combine(_data_directory, "photos", "dañada.enc");
        Directory.CreateDirectory(Path.GetDirectoryName(damaged_path)!);
        File.WriteAllBytes(damaged_path, [1, 2, 3]);
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();

        var outcome = await rotation.RunPendingAsync();

        Assert.Equal(KeyRotationStatus.Rotated, outcome.Status);
        Assert.Equal(1, outcome.UnreadablePhotoCount);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(damaged_path));
    }

    [Fact]
    public void CancelRequest_RemovesPendingRequest()
    {
        var rotation = new MasterKeyRotation(_data_directory);
        rotation.Request();

        rotation.CancelRequest();

        Assert.False(rotation.IsPending);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_data_directory))
        {
            Directory.Delete(_data_directory, recursive: true);
        }
    }

    private void CreateDatabase(byte[] key, string name)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _database_path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = Convert.ToBase64String(key),
            Pooling = false
        }.ToString());
        connection.Open();
        Execute(connection, "PRAGMA journal_mode = 'wal';");
        Execute(connection, "CREATE TABLE items (name TEXT NOT NULL);");
        Execute(connection, $"INSERT INTO items (name) VALUES ('{name}');");
    }

    private string ReadName(byte[] key)
    {
        using var connection = MasterKeyRotation.OpenDatabase(_database_path, key);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM items;";
        return (string)command.ExecuteScalar()!;
    }

    private string WritePhoto(string name, byte[] content, byte[] key)
    {
        var photos_directory = Path.Combine(_data_directory, "photos");
        Directory.CreateDirectory(photos_directory);
        var path = Path.Combine(photos_directory, $"{name}.enc");
        File.WriteAllBytes(path, PhotoCipher.Encrypt(content, key));
        return path;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
