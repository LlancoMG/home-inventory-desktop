using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Catalog;

public sealed class Category : Entity
{
    private readonly List<CategoryField> _fields = [];

    private Category() : base()
    {
        Name = string.Empty;
        Icon = string.Empty;
        Color = string.Empty;
    }

    private Category(Guid household_id, string name, string icon, string color, bool is_system, int? expiry_alert_days) : base(household_id)
    {
        Name = name;
        Icon = icon;
        Color = color;
        IsSystem = is_system;
        ExpiryAlertDays = expiry_alert_days;
    }

    public string Name { get; private set; }

    public string Icon { get; private set; }

    public string Color { get; private set; }

    public bool IsSystem { get; private set; }

    public int? ExpiryAlertDays { get; private set; }

    public IReadOnlyList<CategoryField> Fields => _fields;

    public static DomainResult<Category> Create(
        Guid household_id,
        string name,
        string icon,
        string color,
        bool is_system,
        int? expiry_alert_days)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<Category>.Failure("Category.HouseholdRequired", "El hogar es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Category>.Failure("Category.NameRequired", "El nombre de la categoría es obligatorio.");
        }

        if (expiry_alert_days is < 0)
        {
            return DomainResult<Category>.Failure("Category.InvalidExpiryAlert", "Los días de aviso no pueden ser negativos.");
        }

        return DomainResult<Category>.Success(new Category(
            household_id,
            name.Trim(),
            icon.Trim(),
            color.Trim(),
            is_system,
            expiry_alert_days));
    }

    public DomainResult<CategoryField> AddField(
        string key,
        string label,
        CategoryFieldDataType data_type,
        bool is_required,
        IEnumerable<string>? options,
        int sort_order)
    {
        var result = CategoryField.Create(HouseholdId, Id, key, label, data_type, is_required, options, sort_order);
        if (!result.IsSuccess)
        {
            return result;
        }

        if (_fields.Any(field => string.Equals(field.Key, result.Value!.Key, StringComparison.OrdinalIgnoreCase)))
        {
            return DomainResult<CategoryField>.Failure("CategoryField.DuplicateKey", "La categoría ya tiene un campo con esa clave.");
        }

        _fields.Add(result.Value!);
        MarkUpdated(DateTimeOffset.UtcNow);
        return result;
    }

    public DomainResult<Category> Update(
        string name,
        string icon,
        string color,
        int? expiry_alert_days,
        DateTimeOffset occurred_at_utc)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Category>.Failure("Category.NameRequired", "El nombre de la categoría es obligatorio.");
        }

        if (expiry_alert_days is < 0)
        {
            return DomainResult<Category>.Failure("Category.InvalidExpiryAlert", "Los días de aviso no pueden ser negativos.");
        }

        Name = name.Trim();
        Icon = string.IsNullOrWhiteSpace(icon) ? "box" : icon.Trim();
        Color = string.IsNullOrWhiteSpace(color) ? "#4F8CFF" : color.Trim();
        ExpiryAlertDays = expiry_alert_days;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Category>.Success(this);
    }
}
