using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Persistence;

namespace HomeInventory.Infrastructure.Hosting;

/// <summary>
/// Origen de los datos del inventario, sea la base local cifrada (SQLite) o
/// PostgreSQL en la nube. El asistente y las alertas solo dependen de esto,
/// así el mismo código corre en el escritorio y en el servidor.
/// </summary>
public interface IInventoryStore
{
    /// <summary>Carpeta local para registros y estado del asistente.</summary>
    string DataDirectory { get; }

    /// <summary>Carpeta del asistente del hogar (token, chats, cursor de Telegram); cada hogar tiene su bot.</summary>
    string AssistantDirectory { get; }

    Guid HouseholdId { get; }

    AppDbContext CreateContext(Guid? current_user_id = null);

    IPhotoStorageService CreatePhotoStorageService();
}
