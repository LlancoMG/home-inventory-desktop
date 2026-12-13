using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Attachments;

public sealed class Attachment : Entity
{
    private Attachment() : base()
    {
        StoragePath = string.Empty;
        ThumbnailPath = string.Empty;
        ContentType = string.Empty;
    }

    private Attachment(
        Guid household_id,
        AttachmentOwnerType owner_type,
        Guid owner_id,
        string storage_path,
        string thumbnail_path,
        string content_type,
        long size_bytes,
        bool is_primary) : base(household_id)
    {
        OwnerType = owner_type;
        OwnerId = owner_id;
        StoragePath = storage_path;
        ThumbnailPath = thumbnail_path;
        ContentType = content_type;
        SizeBytes = size_bytes;
        IsPrimary = is_primary;
    }

    public AttachmentOwnerType OwnerType { get; private set; }

    public Guid OwnerId { get; private set; }

    public string StoragePath { get; private set; }

    public string ThumbnailPath { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public bool IsPrimary { get; private set; }

    public static Attachment Create(
        Guid household_id,
        AttachmentOwnerType owner_type,
        Guid owner_id,
        string storage_path,
        string thumbnail_path,
        string content_type,
        long size_bytes,
        bool is_primary = false)
    {
        if (household_id == Guid.Empty)
        {
            throw new ArgumentException("El hogar es obligatorio.", nameof(household_id));
        }

        if (owner_id == Guid.Empty)
        {
            throw new ArgumentException("El identificador del propietario es obligatorio.", nameof(owner_id));
        }

        if (string.IsNullOrWhiteSpace(storage_path))
        {
            throw new ArgumentException("La ruta de almacenamiento es obligatoria.", nameof(storage_path));
        }

        if (string.IsNullOrWhiteSpace(thumbnail_path))
        {
            throw new ArgumentException("La ruta de la miniatura es obligatoria.", nameof(thumbnail_path));
        }

        if (string.IsNullOrWhiteSpace(content_type))
        {
            throw new ArgumentException("El tipo de contenido es obligatorio.", nameof(content_type));
        }

        if (size_bytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size_bytes), "El tamaño debe ser mayor a cero.");
        }

        return new Attachment(
            household_id,
            owner_type,
            owner_id,
            storage_path.Trim(),
            thumbnail_path.Trim(),
            content_type.Trim().ToLowerInvariant(),
            size_bytes,
            is_primary);
    }

    public void SetPrimary(bool is_primary, DateTimeOffset occurred_at_utc)
    {
        if (IsPrimary == is_primary)
        {
            return;
        }

        IsPrimary = is_primary;
        MarkUpdated(occurred_at_utc);
    }
}
