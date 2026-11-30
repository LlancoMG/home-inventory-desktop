using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record ListContactsQuery;

/// <summary>
/// Lista los contactos del hogar ordenados por nombre. La pantalla de
/// préstamos la usa para elegir a quién se presta un artículo.
/// </summary>
public sealed class ListContactsHandler
{
    private readonly IAppDbContext _db_context;

    public ListContactsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<ContactDto>>> HandleAsync(
        ListContactsQuery query,
        CancellationToken cancellation_token = default)
    {
        var contacts = await _db_context.Contacts
            .AsNoTracking()
            .OrderBy(contact => contact.Name)
            .ToListAsync(cancellation_token);

        var result = contacts
            .Select(contact => new ContactDto(
                contact.Id,
                contact.Name,
                contact.Phone,
                contact.Notes,
                contact.Version))
            .ToList();

        return Result<IReadOnlyList<ContactDto>>.Success(result);
    }
}
