using HomeInventory.Application.Common;
using HomeInventory.Domain.Loans;

namespace HomeInventory.Application.Loans;

public sealed record CreateContactCommand(
    string Name,
    string? Phone = null,
    string? Notes = null);

public sealed class CreateContactHandler
{
    private readonly IAppDbContext _db_context;

    public CreateContactHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<ContactDto>> HandleAsync(
        CreateContactCommand command,
        CancellationToken cancellation_token = default)
    {
        var contact_result = Contact.Create(
            _db_context.HouseholdId,
            command.Name,
            command.Phone,
            command.Notes);

        if (!contact_result.IsSuccess)
        {
            return Result<ContactDto>.Failure(new Error(
                contact_result.Error!.Code,
                contact_result.Error.Message,
                ErrorType.Validation));
        }

        var contact = contact_result.Value!;
        await _db_context.Contacts.AddAsync(contact, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<ContactDto>.Success(new ContactDto(
            contact.Id,
            contact.Name,
            contact.Phone,
            contact.Notes,
            contact.Version));
    }
}
