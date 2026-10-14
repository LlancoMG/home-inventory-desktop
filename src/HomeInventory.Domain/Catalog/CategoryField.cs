using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Catalog;

public sealed class CategoryField : Entity
{
    private CategoryField() : base()
    {
    }

    private CategoryField(
        Guid household_id,
        Guid category_id,
        string key,
        string label,
        CategoryFieldDataType data_type,
        bool is_required,
        IReadOnlyList<string> options,
        int sort_order) : base(household_id)
    {
        CategoryId = category_id;
        Key = key;
        Label = label;
        DataType = data_type;
        IsRequired = is_required;
        Options = options;
        SortOrder = sort_order;
    }

    public Guid CategoryId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string Label { get; private set; } = string.Empty;

    public CategoryFieldDataType DataType { get; private set; }

    public bool IsRequired { get; private set; }

    public IReadOnlyList<string> Options { get; private set; } = [];

    public int SortOrder { get; private set; }

    public static DomainResult<CategoryField> Create(
        Guid household_id,
        Guid category_id,
        string key,
        string label,
        CategoryFieldDataType data_type,
        bool is_required,
        IEnumerable<string>? options,
        int sort_order)
    {
        if (household_id == Guid.Empty || category_id == Guid.Empty)
        {
            return DomainResult<CategoryField>.Failure("CategoryField.InvalidOwner", "El hogar y la categoría son obligatorios.");
        }

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(label))
        {
            return DomainResult<CategoryField>.Failure("CategoryField.NameRequired", "La clave y la etiqueta son obligatorias.");
        }

        if (sort_order < 0)
        {
            return DomainResult<CategoryField>.Failure("CategoryField.InvalidOrder", "El orden no puede ser negativo.");
        }

        var normalized_options = (options ?? [])
            .Where(option => !string.IsNullOrWhiteSpace(option))
            .Select(option => option.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (data_type == CategoryFieldDataType.Choice && normalized_options.Length == 0)
        {
            return DomainResult<CategoryField>.Failure("CategoryField.OptionsRequired", "Un campo de opciones debe tener al menos una opción.");
        }

        return DomainResult<CategoryField>.Success(new CategoryField(
            household_id,
            category_id,
            key.Trim(),
            label.Trim(),
            data_type,
            is_required,
            normalized_options,
            sort_order));
    }
}
