using System.IO;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Data;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Desktop.Services;

/// <summary>Qué hacer si la base en la nube ya tiene datos al pasar a la nube.</summary>
public enum ExistingCloudDataChoice
{
    /// <summary>No tocar nada y avisar (opción por defecto).</summary>
    Abort,

    /// <summary>Usar lo que ya está en la nube, sin copiar los datos de esta PC.</summary>
    UseCloudData,

    /// <summary>Vaciar la nube y copiar los datos de esta PC.</summary>
    ReplaceWithLocal
}

public sealed record CloudProbe(bool HasData, IReadOnlyList<Guid> HouseholdIds);

/// <summary>
/// Cambia la ubicación de los datos entre esta PC y PostgreSQL en la nube,
/// migrando el inventario, las fotos y los ajustes del asistente (T-15.03).
/// El origen nunca se borra: al volver a local la base anterior se aparta con
/// otro nombre y la nube conserva sus datos. El cambio rige al reiniciar.
/// </summary>
public sealed class DataLocationService
{
    private readonly InventoryDatabase _database;
    private readonly DataLocationStore _store;
    private readonly InventoryDataMigrator _migrator = new();

    public DataLocationService(InventoryDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _store = new DataLocationStore(database.DataDirectory);
    }

    public bool IsCloud => _database.IsCloud;

    /// <summary>Datos guardados, también en modo local, para precargar el formulario.</summary>
    public DataLocation Saved => _store.Load();

    public string Describe() => _database.Cloud is { } cloud
        ? $"En la nube: {cloud.Settings}. El asistente y los avisos corren en el servidor."
        : "En esta PC (base local cifrada).";

    public async Task<Result<CloudProbe>> ProbeAsync(CloudConnectionSettings settings, CancellationToken cancellation_token = default)
    {
        var validation = settings.Validate();
        if (validation.IsFailure)
        {
            return Result<CloudProbe>.Failure(validation.Error!);
        }

        var cloud = new CloudInventoryStore(settings, _database.DataDirectory, _database.HouseholdId);
        var prepared = await cloud.PrepareAsync(cancellation_token);
        if (prepared.IsFailure)
        {
            return Result<CloudProbe>.Failure(prepared.Error!);
        }

        var households = await cloud.ListHouseholdIdsAsync(cancellation_token);
        return Result<CloudProbe>.Success(new CloudProbe(households.Count > 0, households));
    }

    public async Task<Result<InventoryMigrationSummary?>> MoveToCloudAsync(
        CloudConnectionSettings settings,
        ExistingCloudDataChoice existing_data_choice,
        IProgress<string>? progress = null,
        CancellationToken cancellation_token = default)
    {
        var probe = await ProbeAsync(settings, cancellation_token);
        if (probe.IsFailure)
        {
            return Result<InventoryMigrationSummary?>.Failure(probe.Error!);
        }

        var household_id = _database.LocalHouseholdId;
        var cloud = new CloudInventoryStore(settings, _database.DataDirectory, household_id);
        InventoryMigrationSummary? summary = null;
        if (probe.Value!.HasData && existing_data_choice == ExistingCloudDataChoice.Abort)
        {
            return Result<InventoryMigrationSummary?>.Failure(CloudErrors.TargetNotEmpty);
        }

        if (probe.Value.HasData && existing_data_choice == ExistingCloudDataChoice.UseCloudData)
        {
            household_id = probe.Value.HouseholdIds.Contains(household_id) ? household_id : probe.Value.HouseholdIds[0];
            cloud = cloud.ForHousehold(household_id);
        }
        else
        {
            var target = cloud.CreateMigrationEndpoint();
            if (probe.Value.HasData)
            {
                progress?.Report("Vaciando la base en la nube…");
                await _migrator.ClearAsync(target, cancellation_token);
            }

            var migrated = await _migrator.MigrateAsync(_database.CreateLocalMigrationEndpoint(), target, progress, cancellation_token);
            if (migrated.IsFailure)
            {
                return Result<InventoryMigrationSummary?>.Failure(migrated.Error!);
            }

            summary = migrated.Value;
            progress?.Report("Copiando los ajustes del asistente…");
            foreach (var assistant_household_id in LocalAssistantHouseholdIds())
            {
                await CopyAssistantSettingsAsync(
                    LocalSecrets(assistant_household_id),
                    LocalAccess(assistant_household_id),
                    CloudSecrets(cloud, assistant_household_id),
                    CloudAccess(cloud, assistant_household_id),
                    cancellation_token);
            }
        }

        await cloud.CreateSettingsStore().SetAsync(CloudSettingsStore.server_household_key, household_id.ToString("D"), cancellation_token);
        _store.Save(new DataLocation(DataLocationMode.Cloud, settings, household_id));
        return Result<InventoryMigrationSummary?>.Success(summary);
    }

    public async Task<Result<InventoryMigrationSummary>> MoveToLocalAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellation_token = default)
    {
        if (_database.Cloud is not { } cloud)
        {
            return Result<InventoryMigrationSummary>.Failure(new Error("Cloud.not_cloud", "Los datos ya están en esta PC.", ErrorType.Conflict));
        }

        progress?.Report("Apartando la base local anterior…");
        var archived_path = await _database.ArchiveLocalDatabaseAsync(cancellation_token);
        var migrated = await _migrator.MigrateAsync(cloud.CreateMigrationEndpoint(), _database.CreateLocalMigrationEndpoint(), progress, cancellation_token);
        if (migrated.IsFailure)
        {
            _database.RestoreArchivedLocalDatabase(archived_path);
            return migrated;
        }

        progress?.Report("Copiando los ajustes del asistente…");
        foreach (var assistant_household_id in await cloud.ListHouseholdIdsAsync(cancellation_token))
        {
            await CopyAssistantSettingsAsync(
                CloudSecrets(cloud, assistant_household_id),
                CloudAccess(cloud, assistant_household_id),
                LocalSecrets(assistant_household_id),
                LocalAccess(assistant_household_id),
                cancellation_token);
        }
        _database.SaveLocalHouseholdId(cloud.HouseholdId);
        _store.Save(new DataLocation(DataLocationMode.Local, cloud.Settings, cloud.HouseholdId));
        return migrated;
    }

    /// <summary>
    /// Copia el token, la clave y la lista blanca. Los cursores de avisos viajan
    /// con la lista, así el bot no repite avisos ya enviados al cambiar de lugar.
    /// </summary>
    private static async Task CopyAssistantSettingsAsync(
        IAssistantSecretStore source_secrets,
        IAssistantAccessStore source_access,
        IAssistantSecretStore target_secrets,
        IAssistantAccessStore target_access,
        CancellationToken cancellation_token)
    {
        if (await source_secrets.GetTelegramTokenAsync(cancellation_token) is { } token)
        {
            await target_secrets.SaveTelegramTokenAsync(token, cancellation_token);
        }

        if (await source_secrets.GetGeminiKeyAsync(cancellation_token) is { } key)
        {
            await target_secrets.SaveGeminiKeyAsync(key, cancellation_token);
        }

        await target_access.SaveAsync(await source_access.LoadAsync(cancellation_token), cancellation_token);
    }

    /// <summary>Hogares con carpeta del asistente en esta PC (cada uno tiene su bot).</summary>
    private IEnumerable<Guid> LocalAssistantHouseholdIds()
    {
        var households_directory = Path.Combine(_database.DataDirectory, AssistantSettingsPaths.households_folder);
        if (!Directory.Exists(households_directory))
        {
            return [];
        }

        return Directory.EnumerateDirectories(households_directory)
            .Select(Path.GetFileName)
            .Select(name => Guid.TryParse(name, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
    }

    private DpapiAssistantSecretStore LocalSecrets(Guid household_id) =>
        new(AssistantSettingsPaths.ForHousehold(_database.DataDirectory, household_id));

    private JsonAssistantAccessStore LocalAccess(Guid household_id) =>
        new(AssistantSettingsPaths.ForHousehold(_database.DataDirectory, household_id));

    private static CloudAssistantSecretStore CloudSecrets(CloudInventoryStore cloud, Guid household_id) =>
        new(cloud.CreateSettingsStore().ForHousehold(household_id));

    private static CloudAssistantAccessStore CloudAccess(CloudInventoryStore cloud, Guid household_id) =>
        new(cloud.CreateSettingsStore().ForHousehold(household_id));
}
