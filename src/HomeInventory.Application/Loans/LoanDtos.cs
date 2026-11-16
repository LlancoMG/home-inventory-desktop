using HomeInventory.Domain.Loans;

namespace HomeInventory.Application.Loans;

public sealed record ContactDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Notes,
    long Version);

public sealed record LoanDto(
    Guid Id,
    Guid ItemId,
    string ItemName,
    Guid ContactId,
    string ContactName,
    Guid LotId,
    decimal Quantity,
    DateTimeOffset LoanedAtUtc,
    DateOnly ExpectedReturnDate,
    DateTimeOffset? ReturnedAtUtc,
    LoanStatus Status,
    bool IsOverdue,
    string? Notes,
    long Version);
