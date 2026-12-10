using HomeInventory.Application.Loans;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Loans;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Panel de préstamos rediseñado: contadores por estado, orden por urgencia,
/// plazos en palabras, formularios que se despliegan y devolución desde la
/// tarjeta, además del contador del botón «Préstamos».
/// </summary>
public sealed class LoansPanelTests
{
    [Fact]
    public async Task Counts_Order_AndDueLabels_ShowWhatNeedsAttentionFirst()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Taladro", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var later = await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, today.AddDays(10)));
        var sooner = await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, today.AddDays(3)));
        var returned = await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, today.AddDays(1)));
        Assert.True((await context.Service.ReturnLoanAsync(new ReturnLoanCommand(returned.Value, room_id))).IsSuccess);

        // Diez días después de hoy: «sooner» está vencido y «later» vence hoy.
        context.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(10);
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        Assert.Equal(3, view_model.AllCount);
        Assert.Equal(1, view_model.OpenCount);
        Assert.Equal(1, view_model.OverdueCount);
        Assert.Equal(1, view_model.ReturnedCount);
        Assert.True(view_model.HasOverdue);

        Assert.Equal([sooner.Value, later.Value, returned.Value], view_model.Loans.Select(loan => loan.Id));
        Assert.Equal("Vencido hace 7 días", view_model.Loans[0].DueLabel);
        Assert.Equal("Vence hoy", view_model.Loans[1].DueLabel);
        Assert.True(view_model.Loans[1].IsDueSoon);
        Assert.StartsWith("Devuelto el", view_model.Loans[2].DueLabel, StringComparison.Ordinal);
        Assert.True(view_model.Loans[2].IsReturned);
        Assert.False(view_model.BeginReturnCommand.CanExecute(view_model.Loans[2]));
    }

    [Fact]
    public async Task FilterChips_SelectTheMatchingFilter()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        Assert.True(view_model.IsAllFilter);

        view_model.IsOverdueFilter = true;
        Assert.Equal(LoanStatus.Overdue, view_model.SelectedFilter?.Status);
        Assert.False(view_model.IsAllFilter);

        view_model.IsReturnedFilter = true;
        Assert.Equal(LoanStatus.Returned, view_model.SelectedFilter?.Status);

        view_model.IsOpenFilter = true;
        Assert.Equal(LoanStatus.Open, view_model.SelectedFilter?.Status);

        // Desmarcar un filtro no cambia nada: lo hace marcar otro.
        view_model.IsOpenFilter = false;
        Assert.Equal(LoanStatus.Open, view_model.SelectedFilter?.Status);

        view_model.IsAllFilter = true;
        Assert.Null(view_model.SelectedFilter?.Status);
    }

    [Fact]
    public async Task LendForm_OpensWithQuickDates_AndClosesAfterLending()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Escalera", quantity: 2);
        context.Clock.UtcNow = DateTimeOffset.UtcNow;
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        view_model.ToggleLendFormCommand.Execute(null);
        Assert.True(view_model.IsLendFormOpen);
        Assert.Equal("Disponible: 2 unidad", view_model.SelectedLotAvailableLabel);

        // Contacto nuevo desde el mismo formulario.
        view_model.ToggleNewContactCommand.Execute(null);
        Assert.True(view_model.IsNewContactOpen);
        view_model.ContactNameText = "Bruno";
        await view_model.CreateContactCommand.ExecuteAsync();
        Assert.False(view_model.IsNewContactOpen);
        Assert.Equal("Bruno", view_model.SelectedContact?.Name);

        view_model.SetReturnInDaysCommand.Execute("14");
        var expected_date = DateOnly.FromDateTime(context.Clock.UtcNow.UtcDateTime).AddDays(14);
        Assert.Equal(expected_date.ToDateTime(TimeOnly.MinValue), view_model.ExpectedReturnDate);

        await view_model.LendCommand.ExecuteAsync();

        Assert.False(view_model.HasError, view_model.ErrorMessage);
        Assert.False(view_model.IsLendFormOpen);
        var loan = Assert.Single(view_model.Loans);
        Assert.Equal("Vence en 14 días", loan.DueLabel);
    }

    [Fact]
    public async Task ReturnFromTheCard_ProposesTheOriginalSpace_EvenWhenTheWholeLotWasLent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina");
        var garage_id = await context.CreateRoomAsync(home_id, "Garage");
        await context.CreateItemAsync(garage_id, "Taladro", quantity: 3);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        // Se presta el lote entero: ya no figura entre los prestables.
        await context.Service.LendItemAsync(new LendItemCommand(
            lot.LotId, contact.Value!.Id, 3, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5)));
        context.Clock.UtcNow = DateTimeOffset.UtcNow;
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        var loan = Assert.Single(view_model.Loans);

        await view_model.BeginReturnCommand.ExecuteAsync(loan);

        Assert.True(view_model.IsReturnOpen);
        Assert.Same(loan, view_model.SelectedLoan);
        Assert.Equal(garage_id, view_model.SelectedDestinationSpace?.Id);

        view_model.CancelReturnCommand.Execute(null);
        Assert.False(view_model.IsReturnOpen);

        await view_model.BeginReturnCommand.ExecuteAsync(loan);
        await view_model.ReturnSelectedCommand.ExecuteAsync();

        Assert.False(view_model.HasError, view_model.ErrorMessage);
        Assert.False(view_model.IsReturnOpen);
        Assert.True(view_model.Loans.Single().IsReturned);
    }

    [Fact]
    public async Task LoansButton_ShowsWhatIsStillLent_AndTheOverdueOnes()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Taladro", quantity: 3);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, today.AddDays(2)));
        await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, today.AddDays(9)));
        context.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(5);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.Equal(2, view_model.ActiveLoanCount);
        Assert.Equal(1, view_model.OverdueLoanCount);
        Assert.True(view_model.HasActiveLoans);
        Assert.True(view_model.HasOverdueLoans);
        Assert.Equal("Préstamos: 2 sin devolver, 1 vencido(s)", view_model.LoansToolTip);
    }
}
