using HomeInventory.Application.Common;
using HomeInventory.Domain.Loans;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record ListLoansQuery(LoanStatus? Status = null);

/// <summary>
/// Lista los préstamos con el nombre del artículo y del contacto. El estado
/// vencido se calcula con el reloj, sin esperar al evaluador de alertas.
/// </summary>
public sealed class ListLoansHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public ListLoansHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<LoanDto>>> HandleAsync(
        ListLoansQuery query,
        CancellationToken cancellation_token = default)
    {
        var loans = await _db_context.Loans
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var item_ids = loans.Select(loan => loan.ItemId).Distinct().ToList();
        var items = await _db_context.Items
            .AsNoTracking()
            .Where(item => item_ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellation_token);

        var contact_ids = loans.Select(loan => loan.ContactId).Distinct().ToList();
        var contacts = await _db_context.Contacts
            .AsNoTracking()
            .Where(contact => contact_ids.Contains(contact.Id))
            .ToDictionaryAsync(contact => contact.Id, cancellation_token);

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        var loan_dtos = loans
            .Select(loan => new LoanDto(
                loan.Id,
                loan.ItemId,
                items.TryGetValue(loan.ItemId, out var item) ? item.Name : string.Empty,
                loan.ContactId,
                contacts.TryGetValue(loan.ContactId, out var contact) ? contact.Name : string.Empty,
                loan.LotId,
                loan.Quantity,
                loan.LoanedAtUtc,
                loan.ExpectedReturnDate,
                loan.ReturnedAtUtc,
                loan.EffectiveStatus(today),
                loan.IsOverdue(today),
                loan.Notes,
                loan.Version))
            .Where(dto => query.Status is null || dto.Status == query.Status)
            .OrderBy(dto => dto.Status == LoanStatus.Returned)
            .ThenBy(dto => dto.ExpectedReturnDate)
            .ThenBy(dto => dto.ItemName)
            .ToList();

        return Result<IReadOnlyList<LoanDto>>.Success(loan_dtos);
    }
}
