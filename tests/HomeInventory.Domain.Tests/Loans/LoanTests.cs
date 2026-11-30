using HomeInventory.Domain.Common;
using HomeInventory.Domain.Loans;

namespace HomeInventory.Domain.Tests.Loans;

public sealed class LoanTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");
    private static readonly DateTimeOffset loaned_at = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidLoan_StartsOpen()
    {
        var result = CreateLoan();

        Assert.True(result.IsSuccess);
        var loan = result.Value!;
        Assert.Equal(LoanStatus.Open, loan.Status);
        Assert.Equal(2, loan.Quantity);
        Assert.Equal(new DateOnly(2026, 11, 30), loan.ExpectedReturnDate);
        Assert.Null(loan.ReturnedAtUtc);
        Assert.Equal("Para el almuerzo", loan.Notes);
    }

    [Fact]
    public void Create_WithoutOwner_ReturnsFailure()
    {
        var result = Loan.Create(
            Guid.Empty,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            new DateOnly(2026, 11, 30),
            loaned_at);

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidOwner", result.Error!.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void Create_InvalidQuantity_ReturnsFailure(decimal quantity)
    {
        var result = CreateLoan(quantity: quantity);

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidQuantity", result.Error!.Code);
    }

    [Fact]
    public void Create_ExpectedReturnDateBeforeTheLoan_ReturnsFailure()
    {
        var result = CreateLoan(expected_return_date: new DateOnly(2026, 11, 11));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidExpectedReturnDate", result.Error!.Code);
    }

    [Fact]
    public void Create_ExpectedReturnDateSameDay_IsAllowed()
    {
        var result = CreateLoan(expected_return_date: new DateOnly(2026, 11, 12));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void EffectiveStatus_OpenPastDue_ReturnsOverdue()
    {
        var loan = CreateLoan().Value!;

        Assert.Equal(LoanStatus.Open, loan.EffectiveStatus(new DateOnly(2026, 11, 30)));
        Assert.Equal(LoanStatus.Overdue, loan.EffectiveStatus(new DateOnly(2026, 12, 1)));
        Assert.True(loan.IsOverdue(new DateOnly(2026, 12, 1)));
        Assert.False(loan.IsOverdue(new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public void Return_OpenLoan_SetsReturnedAndVersion()
    {
        var loan = CreateLoan().Value!;
        var original_version = loan.Version;
        var returned_at = loaned_at.AddDays(3);

        var result = loan.Return(returned_at);

        Assert.True(result.IsSuccess);
        Assert.Equal(LoanStatus.Returned, loan.Status);
        Assert.Equal(returned_at, loan.ReturnedAtUtc);
        Assert.Equal(original_version + 1, loan.Version);
    }

    [Fact]
    public void Return_ReturnedLoan_ReturnsFailure()
    {
        var loan = CreateLoan().Value!;
        loan.Return(loaned_at.AddDays(1));

        var result = loan.Return(loaned_at.AddDays(2));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.AlreadyReturned", result.Error!.Code);
    }

    [Fact]
    public void EffectiveStatus_ReturnedLoan_StaysReturnedEvenPastDue()
    {
        var loan = CreateLoan().Value!;
        loan.Return(loaned_at.AddDays(1));

        Assert.Equal(LoanStatus.Returned, loan.EffectiveStatus(new DateOnly(2027, 1, 1)));
        Assert.False(loan.IsOverdue(new DateOnly(2027, 1, 1)));
    }

    private static DomainResult<Loan> CreateLoan(
        decimal quantity = 2,
        DateOnly? expected_return_date = null) =>
        Loan.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            quantity,
            expected_return_date ?? new DateOnly(2026, 11, 30),
            loaned_at,
            "  Para el almuerzo  ");
}
