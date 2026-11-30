using HomeInventory.Application.Loans;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Loans;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class LoansViewModelTests
{
    [Fact]
    public async Task InitializeAsync_EmptyDatabase_ShowsTheEmptyMessage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new LoansViewModel(context.Service, context.Clock);

        await view_model.InitializeAsync();

        Assert.Empty(view_model.Loans);
        Assert.Empty(view_model.LendableLots);
        Assert.Empty(view_model.Contacts);
        Assert.Empty(view_model.DestinationSpaces);
        Assert.True(view_model.IsLoansEmpty);
        Assert.Equal("Todavía no hay préstamos registrados.", view_model.StatusMessage);
        Assert.False(view_model.HasError);
    }

    [Fact]
    public async Task InitializeAsync_LoadsContactsLotsAndDestinations()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana", "555"));
        Assert.True(contact.IsSuccess);

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        var lot = Assert.Single(view_model.LendableLots);
        Assert.Equal("Arroz", lot.ItemName);
        Assert.Equal(5, lot.Quantity);
        Assert.Contains("Cocina", lot.DisplayName);
        var selected_contact = Assert.Single(view_model.Contacts);
        Assert.Equal("Ana", selected_contact.Name);
        Assert.Same(selected_contact, view_model.SelectedContact);
        var destination = Assert.Single(view_model.DestinationSpaces);
        Assert.Equal(room_id, destination.Id);
        Assert.True(view_model.SelectedLot is not null);
        Assert.True(view_model.SelectedDestinationSpace is not null);
    }

    [Fact]
    public async Task LendAsync_CreatesTheLoanAndUpdatesTheStock()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var item_id = await context.CreateItemAsync(room_id, "Arroz", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        Assert.True(contact.IsSuccess);

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLot = view_model.LendableLots.Single();
        view_model.SelectedContact = view_model.Contacts.Single();
        view_model.QuantityText = "2";
        view_model.ExpectedReturnDate = DateTime.UtcNow.Date.AddDays(4);
        view_model.NotesText = "  Para el almuerzo  ";

        await view_model.LendCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.False(view_model.HasError);
        var loan = Assert.Single(view_model.Loans);
        Assert.Equal("Arroz", loan.ItemName);
        Assert.Equal("Ana", loan.ContactName);
        Assert.Equal("2", loan.QuantityLabel);
        Assert.Equal("Vigente", loan.StatusLabel);
        Assert.True(loan.CanReturn);
        Assert.Equal("Prestado a Ana", loan.ContactLabel);
        Assert.Contains("Prestado el", loan.LoanLabel);
        Assert.Contains("Devolver antes del", loan.ScheduleLabel);
        Assert.Equal("1", view_model.QuantityText);
        Assert.Equal(string.Empty, view_model.NotesText);

        var lot = Assert.Single(view_model.LendableLots);
        Assert.Equal(3, lot.Quantity);
        Assert.Contains("Arroz", view_model.StatusMessage);

        var detail = await context.GetItemDetailAsync(item_id);
        Assert.Equal(3, detail.StockLots.Sum(stock_lot => stock_lot.Quantity));
    }

    [Fact]
    public async Task LendAsync_WithoutContact_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 3);

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLot = view_model.LendableLots.Single();
        view_model.SelectedContact = null;

        await view_model.LendAsync();

        Assert.Equal("Selecciona o crea un contacto.", view_model.ErrorMessage);
        Assert.Empty(view_model.Loans);
    }

    [Fact]
    public async Task LendAsync_QuantityGreaterThanTheLot_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 3);
        await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLot = view_model.LendableLots.Single();
        view_model.SelectedContact = view_model.Contacts.Single();
        view_model.QuantityText = "99";
        view_model.ExpectedReturnDate = DateTime.UtcNow.Date.AddDays(4);

        await view_model.LendAsync();

        Assert.Equal("El lote seleccionado no tiene suficiente stock.", view_model.ErrorMessage);
        Assert.Single(view_model.LendableLots);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("no es un número")]
    public async Task LendAsync_InvalidQuantity_ShowsAnError(string quantity_text)
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 3);
        await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLot = view_model.LendableLots.Single();
        view_model.SelectedContact = view_model.Contacts.Single();
        view_model.QuantityText = quantity_text;
        view_model.ExpectedReturnDate = DateTime.UtcNow.Date.AddDays(4);

        await view_model.LendAsync();

        Assert.Equal("La cantidad debe ser mayor que cero.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task LendAsync_WithoutReturnDate_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 3);
        await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLot = view_model.LendableLots.Single();
        view_model.SelectedContact = view_model.Contacts.Single();
        view_model.ExpectedReturnDate = null;

        await view_model.LendAsync();

        Assert.Equal("Indica la fecha prevista de devolución.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task CreateContactAsync_CreatesAndSelectsTheContact()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.ContactNameText = "  Ana  ";
        view_model.ContactPhoneText = "  555-1234  ";

        await view_model.CreateContactCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        var contact = Assert.Single(view_model.Contacts);
        Assert.Equal("Ana", contact.Name);
        Assert.Equal("555-1234", contact.Phone);
        Assert.Same(contact, view_model.SelectedContact);
        Assert.Equal(string.Empty, view_model.ContactNameText);
        Assert.Equal(string.Empty, view_model.ContactPhoneText);
        Assert.Contains("Contacto creado: Ana.", view_model.StatusMessage);
    }

    [Fact]
    public async Task CreateContactAsync_WithoutName_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.CreateContactAsync();

        Assert.Equal("Escribe el nombre del contacto.", view_model.ErrorMessage);
        Assert.Empty(view_model.Contacts);
    }

    [Fact]
    public async Task ReturnSelectedAsync_RestoresTheStockAndMarksTheLoanReturned()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa");
        var item_id = await context.CreateItemAsync(room_id, "Arroz", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        Assert.True(contact.IsSuccess);
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var lend = await context.Service.LendItemAsync(new LendItemCommand(
            lot.LotId,
            contact.Value!.Id,
            2,
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3)));
        Assert.True(lend.IsSuccess, lend.Error?.Message);

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLoan = view_model.Loans.Single();
        view_model.SelectedDestinationSpace = view_model.DestinationSpaces.Single(space => space.Id == pantry_id);

        await view_model.ReturnSelectedCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.False(view_model.HasError);
        var loan = Assert.Single(view_model.Loans);
        Assert.Equal("Devuelto", loan.StatusLabel);
        Assert.False(loan.CanReturn);
        Assert.Contains("Devuelto el", loan.ScheduleLabel);
        Assert.Contains("Despensa", view_model.StatusMessage);

        var pantry_contents = await context.Service.GetSpaceContentsAsync(pantry_id);
        Assert.True(pantry_contents.IsSuccess);
        Assert.Contains(
            pantry_contents.Value!.StockLots,
            stock_lot => stock_lot.ItemId == item_id && stock_lot.Quantity == 2);

        var detail = await context.GetItemDetailAsync(item_id);
        Assert.Equal(5, detail.StockLots.Sum(stock_lot => stock_lot.Quantity));
    }

    [Fact]
    public async Task ReturnSelectedAsync_WithoutLoan_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.ReturnSelectedAsync();

        Assert.Equal("Selecciona un préstamo pendiente de devolución.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task ReturnSelectedAsync_WithoutDestination_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var lend = await context.Service.LendItemAsync(new LendItemCommand(
            lot.LotId,
            contact.Value!.Id,
            1,
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3)));
        Assert.True(lend.IsSuccess, lend.Error?.Message);

        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedLoan = view_model.Loans.Single();
        view_model.SelectedDestinationSpace = null;

        await view_model.ReturnSelectedAsync();

        Assert.Equal("Elige el espacio donde guardar la devolución.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task SelectedFilter_FiltersByEffectiveStatus()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 10);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var expected_date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);

        var open_loan = await context.Service.LendItemAsync(new LendItemCommand(
            lot.LotId, contact.Value!.Id, 1, expected_date));
        var returned_loan = await context.Service.LendItemAsync(new LendItemCommand(
            lot.LotId, contact.Value!.Id, 1, expected_date));
        Assert.True(open_loan.IsSuccess, open_loan.Error?.Message);
        Assert.True(returned_loan.IsSuccess, returned_loan.Error?.Message);

        var returned_result = await context.Service.ReturnLoanAsync(
            new ReturnLoanCommand(returned_loan.Value, pantry_id));
        Assert.True(returned_result.IsSuccess, returned_result.Error?.Message);

        // El servicio valida el préstamo con el reloj del sistema; alineamos el
        // reloj falso para que el filtro compare contra la misma fecha.
        context.Clock.UtcNow = DateTimeOffset.UtcNow;
        var view_model = new LoansViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        Assert.Equal(2, view_model.Loans.Count);

        view_model.SelectedFilter = view_model.Filters.Single(filter => filter.Status == LoanStatus.Returned);
        var returned = Assert.Single(view_model.Loans);
        Assert.Equal(returned_loan.Value, returned.Id);
        Assert.Equal("Devuelto", returned.StatusLabel);

        view_model.SelectedFilter = view_model.Filters.Single(filter => filter.Status == LoanStatus.Open);
        var open = Assert.Single(view_model.Loans);
        Assert.Equal(open_loan.Value, open.Id);

        context.Clock.UtcNow = context.Clock.UtcNow.AddDays(30);
        await view_model.RefreshAsync();
        view_model.SelectedFilter = view_model.Filters.Single(filter => filter.Status == LoanStatus.Overdue);
        var overdue = Assert.Single(view_model.Loans);
        Assert.Equal(open_loan.Value, overdue.Id);
        Assert.True(overdue.IsOverdue);
        Assert.Equal("Vencido", overdue.StatusLabel);

        view_model.SelectedFilter = view_model.Filters.Single(filter => filter.Status == LoanStatus.Open);
        Assert.Empty(view_model.Loans);
        Assert.True(view_model.IsLoansEmpty);
        Assert.Equal("0 préstamos", view_model.CountLabel);
    }

    [Fact]
    public void LoanRowViewModel_FormatsTheRowAndTheStatus()
    {
        var loan = new LoanDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Arroz",
            Guid.NewGuid(),
            "Ana",
            Guid.NewGuid(),
            2,
            new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero),
            new DateOnly(2026, 11, 10),
            null,
            LoanStatus.Open,
            false,
            "  Para el almuerzo  ",
            1);

        var row = new LoanRowViewModel(loan, new DateOnly(2026, 11, 12));

        Assert.Equal("Arroz", row.ItemName);
        Assert.Equal("2", row.QuantityLabel);
        Assert.Equal("Prestado a Ana", row.ContactLabel);
        Assert.Contains("10/11/2026", row.ScheduleLabel);
        Assert.Equal("Vencido", row.StatusLabel);
        Assert.True(row.IsOverdue);
        Assert.True(row.CanReturn);
        Assert.True(row.HasNotes);
        Assert.Equal("  Para el almuerzo  ", row.NotesLabel);

        var returned = loan with
        {
            Status = LoanStatus.Returned,
            ReturnedAtUtc = new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero)
        };
        var returned_row = new LoanRowViewModel(returned, new DateOnly(2026, 11, 12));

        Assert.Equal("Devuelto", returned_row.StatusLabel);
        Assert.False(returned_row.CanReturn);
        Assert.Contains("Devuelto el 09/11/2026", returned_row.ScheduleLabel);
    }

    [Fact]
    public async Task OpenLoansCommand_WhenTheWindowReportsChanges_RefreshesTheMainScreen()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.ViewModel.InitializeAsync();
        context.Dialogs.LoansResult = true;

        await context.ViewModel.OpenLoansCommand.ExecuteAsync();

        Assert.Equal(1, context.Dialogs.LoansOpenCount);
        Assert.Equal("Préstamos actualizados.", context.ViewModel.StatusMessage);

        context.Dialogs.LoansResult = false;
        await context.ViewModel.OpenLoansCommand.ExecuteAsync();
        Assert.Equal(2, context.Dialogs.LoansOpenCount);
    }
}
