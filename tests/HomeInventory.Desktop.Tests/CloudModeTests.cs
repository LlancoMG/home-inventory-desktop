using System.IO;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Modo nube (T-15.03). La copia entre bases se prueba de punta a punta con dos
/// bases SQLCipher reales: el migrador solo usa EF Core y las interfaces de
/// fotos, así que es el mismo código que copia hacia y desde PostgreSQL.
/// </summary>
public sealed class CloudModeTests
{
    private static readonly string valid_data_key = Convert.ToBase64String(new byte[32]);

    [Fact]
    public async Task Migrate_CopiesAllRowsPhotosAndSearchIndex()
    {
        await using var source = await DesktopTestContext.CreateAsync();
        var home_id = await source.CreateHomeAsync();
        var item_id = await source.CreateItemAsync(home_id, "Leche descremada", quantity: 2);
        await source.CreateItemAsync(home_id, "Arroz integral");
        var photo_path = Path.Combine(source.DataDirectory, "foto.jpg");
        await File.WriteAllBytesAsync(photo_path, CreateJpegBytes(640, 480));
        var attached = await source.Service.AttachItemPhotoAsync(item_id, photo_path);
        Assert.True(attached.IsSuccess, attached.Error?.Message);
        await using var target = await DesktopTestContext.CreateAsync();
        await ClearTargetAsync(target);

        var migrated = await new InventoryDataMigrator().MigrateAsync(
            source.Database.CreateLocalMigrationEndpoint(),
            target.Database.CreateLocalMigrationEndpoint());

        Assert.True(migrated.IsSuccess, migrated.Error?.Message);
        Assert.Equal(1, migrated.Value!.Photos);
        Assert.Equal(0, migrated.Value.MissingPhotos);
        Assert.Equal(1, migrated.Value.Households);
        await using var source_context = source.Database.CreateContext();
        await using var target_context = target.Database.CreateLocalMigrationEndpoint().CreateImportContext(source.Database.HouseholdId);
        Assert.Equal(
            await source_context.Items.IgnoreQueryFilters().CountAsync(),
            await target_context.Items.IgnoreQueryFilters().CountAsync());
        Assert.Equal(
            await source_context.StockLots.IgnoreQueryFilters().CountAsync(),
            await target_context.StockLots.IgnoreQueryFilters().CountAsync());
        Assert.Equal(
            await source_context.AuditEntries.IgnoreQueryFilters().CountAsync(),
            await target_context.AuditEntries.IgnoreQueryFilters().CountAsync());
        var copied_attachment = await target_context.Attachments.SingleAsync();
        var original_attachment = await source_context.Attachments.SingleAsync();
        Assert.Equal(original_attachment.Id, copied_attachment.Id);
        Assert.NotEqual(original_attachment.StoragePath, copied_attachment.StoragePath);
        var copied_photo = await target.Database.CreatePhotoStorageService().ReadPhotoAsync(copied_attachment.StoragePath);
        var original_photo = await source.Database.CreatePhotoStorageService().ReadPhotoAsync(original_attachment.StoragePath);
        Assert.Equal(original_photo, copied_photo);
        var found = await new Fts5SearchService(target_context).SearchAsync("leche", 10, CancellationToken.None);
        Assert.Equal(item_id, Assert.Single(found).ItemId);
    }

    [Fact]
    public async Task Migrate_TargetWithData_FailsWithoutTouchingIt()
    {
        await using var source = await DesktopTestContext.CreateAsync();
        await using var target = await DesktopTestContext.CreateAsync();
        var home_id = await target.CreateHomeAsync("Casa destino");

        var migrated = await new InventoryDataMigrator().MigrateAsync(
            source.Database.CreateLocalMigrationEndpoint(),
            target.Database.CreateLocalMigrationEndpoint());

        Assert.True(migrated.IsFailure);
        Assert.Equal(CloudErrors.TargetNotEmpty.Code, migrated.Error!.Code);
        await using var target_context = target.Database.CreateContext();
        Assert.True(await target_context.Spaces.AnyAsync(space => space.Id == home_id));
    }

    [Fact]
    public async Task Clear_RemovesEveryInventoryRow()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateItemAsync(home_id, "Fideos");
        var migrator = new InventoryDataMigrator();

        await migrator.ClearAsync(context.Database.CreateLocalMigrationEndpoint());

        Assert.False(await migrator.HasDataAsync(context.Database.CreateLocalMigrationEndpoint()));
    }

    [Fact]
    public async Task BulkImportContext_DoesNotWriteAuditEntries()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var before = context.Database.CreateContext();
        var audit_before = await before.AuditEntries.IgnoreQueryFilters().CountAsync();
        var endpoint = context.Database.CreateLocalMigrationEndpoint();

        await using (var import_context = endpoint.CreateImportContext(context.Database.HouseholdId))
        {
            var contact = HomeInventory.Domain.Loans.Contact.Create(context.Database.HouseholdId, "Ana");
            import_context.Contacts.Add(contact.Value!);
            await import_context.SaveChangesAsync();
        }

        await using var after = context.Database.CreateContext();
        Assert.Equal(audit_before, await after.AuditEntries.IgnoreQueryFilters().CountAsync());
        Assert.Equal(1, await after.Contacts.CountAsync());
    }

    [Theory]
    [InlineData("leche", "leche:*")]
    [InlineData("  Leche  Entera ", "leche:* & entera:*")]
    [InlineData("caja's & (rojo)", "caja:* & s:* & rojo:*")]
    [InlineData("¡!", "")]
    [InlineData("", "")]
    public void BuildPrefixQuery_KeepsOnlyWordsWithPrefix(string input, string expected)
    {
        Assert.Equal(expected, PostgresItemSearch.BuildPrefixQuery(input));
    }

    [Fact]
    public void PostgresContext_HasItsOwnMigrations()
    {
        using var postgres = new PostgresAppDbContextFactory().CreateDbContext([]);
        using var sqlite = new AppDbContextFactory().CreateDbContext([]);

        var postgres_migrations = postgres.Database.GetMigrations().ToList();
        var sqlite_migrations = sqlite.Database.GetMigrations().ToList();

        Assert.Contains(postgres_migrations, name => name.EndsWith("_InitialPostgres", StringComparison.Ordinal));
        Assert.Contains(postgres_migrations, name => name.EndsWith("_AddCloudSupportTables", StringComparison.Ordinal));
        Assert.DoesNotContain(sqlite_migrations, name => name.EndsWith("_InitialPostgres", StringComparison.Ordinal));
        Assert.Empty(postgres.Model.GetEntityTypes().Select(type => type.GetTableName())
            .Except(sqlite.Model.GetEntityTypes().Select(type => type.GetTableName())));
        Assert.True(postgres.IsPostgres);
        Assert.False(sqlite.IsPostgres);
    }

    [Fact]
    public void ConnectionString_UsesVerifyFullOnlyWithCertificate()
    {
        var certificate_path = Path.GetTempFileName();
        try
        {
            var with_certificate = Settings() with { RootCertificatePath = certificate_path };

            Assert.Contains("SSL Mode=VerifyFull", with_certificate.BuildConnectionString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SSL Mode=Require", Settings().BuildConnectionString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SSL Mode=Disable", (Settings() with { RequireTls = false }).BuildConnectionString(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secreta", Settings().ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(certificate_path);
        }
    }

    [Fact]
    public void Validate_RejectsBadValues()
    {
        Assert.True(Settings().Validate().IsSuccess);
        Assert.Equal(CloudErrors.InvalidHost, (Settings() with { Host = "mi host" }).Validate().Error);
        Assert.Equal(CloudErrors.InvalidPort, (Settings() with { Port = 0 }).Validate().Error);
        Assert.Equal(CloudErrors.MissingPassword, (Settings() with { Password = "" }).Validate().Error);
        Assert.Equal(CloudErrors.InvalidDataKey, (Settings() with { DataKeyBase64 = "corta" }).Validate().Error);
        Assert.Equal(CloudErrors.CertificateNotFound, (Settings() with { RootCertificatePath = "Z:/no/existe.crt" }).Validate().Error);
        Assert.True(CloudConnectionSettings.IsValidDataKey(CloudConnectionSettings.GenerateDataKey()));
    }

    [Fact]
    public void ServerOptions_ReadSecretsFromFilesAndDefaults()
    {
        var files = new Dictionary<string, string>
        {
            [CloudServerOptions.default_password_file] = "clave-postgres\n",
            [CloudServerOptions.default_data_key_file] = valid_data_key + "\n"
        };

        var loaded = CloudServerOptions.Load(_ => null, path => files.GetValueOrDefault(path));

        Assert.True(loaded.IsSuccess, loaded.Error?.Message);
        Assert.Equal("postgres", loaded.Value!.Connection.Host);
        Assert.Equal("clave-postgres", loaded.Value.Connection.Password);
        Assert.False(loaded.Value.Connection.RequireTls);
        Assert.Equal(CloudServerOptions.default_data_directory, loaded.Value.DataDirectory);
    }

    [Fact]
    public void ServerOptions_MissingDataKeyOrBadPort_Fails()
    {
        var without_key = CloudServerOptions.Load(_ => null, path => path == CloudServerOptions.default_password_file ? "x" : null);
        var bad_port = CloudServerOptions.Load(
            name => name == CloudServerOptions.port_variable ? "abc" : null,
            _ => valid_data_key);

        Assert.Equal(CloudErrors.InvalidDataKey, without_key.Error);
        Assert.Equal(CloudErrors.InvalidPort, bad_port.Error);
    }

    [Fact]
    public void Pairing_ExportImportAndChangeEvent()
    {
        var source = new AssistantPairingService();
        var changes = 0;
        source.CodeChanged += (_, _) => changes++;
        var user_id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var code = source.GenerateCode(user_id, now);
        var target = new AssistantPairingService();

        target.Import(source.Export());
        var redeemed = target.Redeem(10, 20, code, now);

        Assert.Equal(1, changes);
        Assert.True(redeemed.IsSuccess);
        Assert.Equal(user_id, redeemed.Value);
        Assert.True(target.Export()!.Used);
        source.RevokeCode();
        Assert.Null(source.Export());
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Sync_DoesNotReviveACodeAlreadyRedeemedHere()
    {
        var pairing = new AssistantPairingService();
        var user_id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var code = pairing.GenerateCode(user_id, now);
        var published = pairing.Export();
        Assert.True(pairing.Redeem(1, 2, code, now).IsSuccess);
        var settings = new CloudSettingsStore(() => throw new InvalidOperationException("sin base"), new byte[32]);
        var sync = new CloudAssistantSync(settings, new AssistantAccessService(new MemoryAccessStore()), pairing, new CloudAssistantPairingStore(settings));

        sync.ApplyPairing(published);
        var other = published! with { Code = "123456", Used = false };
        sync.ApplyPairing(other);

        Assert.Equal("123456", pairing.Export()!.Code);
        Assert.False(pairing.Export()!.Used);
    }

    [Fact]
    public async Task SharedAccessStore_ReloadsBeforeEachChange()
    {
        var store = new MemoryAccessStore { Shared = true };
        var service = new AssistantAccessService(store);
        await service.InitializeAsync();
        var linked_user = Guid.CreateVersion7();
        // Otro proceso agregó un chat después de que este cargó la lista.
        store.Settings = store.Settings with
        {
            Chats = [new AssistantChatAccess(5, 6, "Ana", linked_user, false, DateTimeOffset.UtcNow)]
        };

        await service.SetModelAsync("gemini-otro");

        Assert.Single(store.Settings.Chats);
        Assert.Equal("gemini-otro", store.Settings.Model);
        await service.RefreshAsync();
        Assert.NotNull(service.Find(5));
    }

    [Fact]
    public void DataLocationStore_RoundTripsAndToleratesDamage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new DataLocationStore(directory);
            Assert.Equal(DataLocationMode.Local, store.Load().Mode);
            var household_id = Guid.CreateVersion7();

            store.Save(new DataLocation(DataLocationMode.Cloud, Settings(), household_id));
            var loaded = store.Load();

            Assert.True(loaded.IsCloud);
            Assert.Equal("secreta", loaded.Cloud!.Password);
            Assert.Equal(household_id, loaded.CloudHouseholdId);
            Assert.DoesNotContain("secreta", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
            File.WriteAllText(store.FilePath, "dañado");
            Assert.False(store.Load().IsCloud);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DataLocationStore_Save_KeepsOwnCertificateCopy()
    {
        var directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        var external_directory = Path.Combine(directory, "escritorio");
        Directory.CreateDirectory(external_directory);
        try
        {
            var external_certificate = Path.Combine(external_directory, "ca.crt");
            File.WriteAllText(external_certificate, "certificado");
            var store = new DataLocationStore(directory);

            store.Save(new DataLocation(DataLocationMode.Cloud, Settings() with { RootCertificatePath = external_certificate }, Guid.CreateVersion7()));
            File.Delete(external_certificate);
            var loaded = store.Load();

            Assert.Equal(store.CertificatePath, loaded.Cloud!.RootCertificatePath);
            Assert.Equal("certificado", File.ReadAllText(store.CertificatePath));
            Assert.True(loaded.Cloud.Validate().IsSuccess);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DataLocationStore_Load_AdoptsCertificateSavedOutside()
    {
        var directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var external_certificate = Path.Combine(directory, "ca.crt");
            var store = new DataLocationStore(directory);
            // Sin archivo al guardar, la ruta externa queda tal cual (como en una
            // instalación anterior a la copia propia).
            store.Save(new DataLocation(DataLocationMode.Cloud, Settings() with { RootCertificatePath = external_certificate }, Guid.CreateVersion7()));
            Assert.Equal(external_certificate, store.Load().Cloud!.RootCertificatePath);

            File.WriteAllText(external_certificate, "certificado");
            var adopted = store.Load();

            Assert.Equal(store.CertificatePath, adopted.Cloud!.RootCertificatePath);
            Assert.True(File.Exists(store.CertificatePath));
            Assert.Equal(store.CertificatePath, new DataLocationStore(directory).Load().Cloud!.RootCertificatePath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Prepare_MissingCertificate_SaysWhichFileIsMissing()
    {
        var missing_certificate = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "ca.crt");
        var store = new CloudInventoryStore(
            Settings() with { RootCertificatePath = missing_certificate },
            Path.GetTempPath(),
            Guid.CreateVersion7());

        var prepared = await store.PrepareAsync();

        Assert.True(prepared.IsFailure);
        Assert.Equal(CloudErrors.CertificateNotFound.Code, prepared.Error!.Code);
        Assert.Contains(missing_certificate, prepared.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Initialize_CloudUnreachable_ThrowsAndForceLocalOpens()
    {
        var directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        new DataLocationStore(directory).Save(new DataLocation(
            DataLocationMode.Cloud,
            Settings() with { Host = "127.0.0.1", Port = 1 },
            Guid.CreateVersion7()));

        await Assert.ThrowsAsync<CloudUnavailableException>(() =>
            InventoryDatabase.InitializeAsync(directory, seed_demo_data: false));
        var local = await InventoryDatabase.InitializeAsync(directory, seed_demo_data: false, force_local: true);

        Assert.False(local.IsCloud);
        Assert.Equal(local.LocalHouseholdId, local.HouseholdId);
        local.ClearPool();
    }

    [Fact]
    public async Task DataLocationService_LocalMode_RejectsInvalidProbeAndMoveToLocal()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var service = new DataLocationService(context.Database);

        var probe = await service.ProbeAsync(Settings() with { Host = "" });
        var to_local = await service.MoveToLocalAsync();

        Assert.False(service.IsCloud);
        Assert.Contains("esta PC", service.Describe(), StringComparison.Ordinal);
        Assert.Equal(CloudErrors.InvalidHost, probe.Error);
        Assert.True(to_local.IsFailure);
    }

    [Fact]
    public async Task AssistantHost_RunsRemotely_ReportsRemoteWithoutPolling()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var host = new AssistantHostService(
            context.Database,
            new ThrowingSecretStore(),
            new AssistantAccessService(new MemoryAccessStore()),
            new AssistantPairingService(),
            new AssistantRateLimiter(),
            new HomeInventory.Infrastructure.Assistant.FileAssistantAuditLog(context.DataDirectory),
            runs_remotely: true);

        await host.StartAsync();

        Assert.Equal(AssistantHostState.Remote, host.Status.State);
        Assert.True(host.RunsRemotely);
    }

    [Fact]
    public async Task SecurityPanel_WithDataLocation_ShowsSectionInLocalMode()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);
        var location = new DataLocationService(context.Database);

        SecurityPanelTests.RunOnSta(() =>
        {
            var panel = new HomeInventory.Desktop.Views.SecurityPanel(security, new FakeDialogService(), () => null, () => { }, data_location: location);
            var sections = (System.Windows.Controls.StackPanel)panel.FindName("SectionsPanel");
            var section = Assert.IsType<HomeInventory.Desktop.Views.DataLocationSection>(sections.Children[0]);
            Assert.Equal(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)section.FindName("MoveToCloudButton")).Visibility);
            Assert.Equal(System.Windows.Visibility.Collapsed, ((System.Windows.FrameworkElement)section.FindName("MoveToLocalButton")).Visibility);
            Assert.Equal(System.Windows.Visibility.Visible, ((System.Windows.FrameworkElement)panel.FindName("BackupSection")).Visibility);
            Assert.Equal(CloudConnectionSettings.default_port, section.ReadSettings().Port);
        });
    }

    [Fact]
    public void DescribeSummary_MentionsMissingPhotosOnlyWhenAny()
    {
        var complete = HomeInventory.Desktop.Views.DataLocationSection.DescribeSummary("Listo.", new InventoryMigrationSummary(1, 10, 2, 0, 3));
        var missing = HomeInventory.Desktop.Views.DataLocationSection.DescribeSummary("Listo.", new InventoryMigrationSummary(1, 10, 2, 1, 3));

        Assert.DoesNotContain("faltaban", complete, StringComparison.Ordinal);
        Assert.Contains("1 fotos ya faltaban", missing, StringComparison.Ordinal);
        Assert.Equal("Listo.", HomeInventory.Desktop.Views.DataLocationSection.DescribeSummary("Listo.", null));
    }

    private static CloudConnectionSettings Settings() =>
        new("nube.ejemplo.com", 5432, "home_inventory", "home_inventory", "secreta", valid_data_key);

    // La base nueva trae el hogar propio: se vacía para que sea un destino limpio.
    private static async Task ClearTargetAsync(DesktopTestContext target) =>
        await new InventoryDataMigrator().ClearAsync(target.Database.CreateLocalMigrationEndpoint());

    private static byte[] CreateJpegBytes(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.CornflowerBlue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private sealed class MemoryAccessStore : ISharedAssistantAccessStore
    {
        public bool Shared { get; init; }

        public AssistantAccessSettings Settings { get; set; } = AssistantAccessSettings.Default;

        public Task<AssistantAccessSettings> LoadAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(Settings);

        public Task<Result> SaveAsync(AssistantAccessSettings settings, CancellationToken cancellation_token = default)
        {
            Settings = settings;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class ThrowingSecretStore : IAssistantSecretStore
    {
        public Task<AssistantSecretStatus> GetStatusAsync(CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<string?> GetTelegramTokenAsync(CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<string?> GetGeminiKeyAsync(CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<Result> SaveTelegramTokenAsync(string token, CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<Result> SaveGeminiKeyAsync(string key, CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<Result> DeleteTelegramTokenAsync(CancellationToken cancellation_token = default) => throw new InvalidOperationException();

        public Task<Result> DeleteGeminiKeyAsync(CancellationToken cancellation_token = default) => throw new InvalidOperationException();
    }
}
