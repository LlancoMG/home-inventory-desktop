using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Loans;

/// <summary>Persona a la que se le presta un artículo.</summary>
public sealed class Contact : Entity
{
    private Contact() : base()
    {
        Name = string.Empty;
    }

    private Contact(Guid household_id, string name, string? phone, string? notes) : base(household_id)
    {
        Name = name.Trim();
        Phone = Normalize(phone);
        Notes = Normalize(notes);
    }

    public string Name { get; private set; }

    public string? Phone { get; private set; }

    public string? Notes { get; private set; }

    public static DomainResult<Contact> Create(
        Guid household_id,
        string name,
        string? phone = null,
        string? notes = null)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<Contact>.Failure("Contact.InvalidOwner", "El hogar es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Contact>.Failure("Contact.NameRequired", "El nombre del contacto es obligatorio.");
        }

        return DomainResult<Contact>.Success(new Contact(household_id, name, phone, notes));
    }

    public DomainResult<Contact> Update(
        string name,
        string? phone,
        string? notes,
        DateTimeOffset occurred_at_utc)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Contact>.Failure("Contact.NameRequired", "El nombre del contacto es obligatorio.");
        }

        Name = name.Trim();
        Phone = Normalize(phone);
        Notes = Normalize(notes);
        MarkUpdated(occurred_at_utc);
        return DomainResult<Contact>.Success(this);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
