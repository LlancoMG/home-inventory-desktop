using HomeInventory.Application.Common;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Loans;

public sealed class LoanUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public LoanUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _current_user = new CurrentUser(_user_id, _household_id);
        _clock = new TestClock(new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    // --- CU-50: CreateContact ---

    [Fact]
    public async Task CreateContact_ValidData_PersistsTheContact()
    {
        var handler = new CreateContactHandler(_db_context);

        var result = await handler.HandleAsync(new CreateContactCommand("  Ana  ", "  555-1234  ", "  Vecina  "));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("Ana", result.Value!.Name);
        Assert.Equal("555-1234", result.Value.Phone);
        Assert.Equal("Vecina", result.Value.Notes);
        var stored = await _db_context.Contacts.SingleAsync();
        Assert.Equal(result.Value.Id, stored.Id);
    }

    [Fact]
    public async Task CreateContact_EmptyName_Fails()
    {
        var handler = new CreateContactHandler(_db_context);

        var result = await handler.HandleAsync(new CreateContactCommand("   "));

        Assert.False(result.IsSuccess);
        Assert.Equal("Contact.NameRequired", result.Error!.Code);
        Assert.Empty(await _db_context.Contacts.ToListAsync());
    }

    // --- CU-51: LendItem ---

    [Fact]
    public async Task LendItem_DeductsTheLotAndRegistersTheLoan()
    {
        var context = await CreateStockAsync(quantity: 10, expiry_date: new DateOnly(2027, 1, 1));
        var contact_id = await CreateContactAsync("Ana");

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            contact_id,
            4,
            new DateOnly(2026, 11, 30),
            "  Para el almuerzo  "));

        Assert.True(result.IsSuccess, result.Error?.Message);

        var loan = await _db_context.Loans.FindAsync(result.Value);
        Assert.NotNull(loan);
        Assert.Equal(context.ItemId, loan.ItemId);
        Assert.Equal(context.LotId, loan.LotId);
        Assert.Equal(contact_id, loan.ContactId);
        Assert.Equal(4, loan.Quantity);
        Assert.Equal(LoanStatus.Open, loan.Status);
        Assert.Null(loan.ReturnedAtUtc);
        Assert.Equal("Para el almuerzo", loan.Notes);

        var lot = await _db_context.StockLots.FindAsync(context.LotId);
        Assert.NotNull(lot);
        Assert.Equal(6, lot.Quantity);
        Assert.Equal(StockLotStatus.Active, lot.Status);

        var movement = await _db_context.StockMovements.SingleAsync();
        Assert.Equal(StockMovementType.Loan, movement.Type);
        Assert.Equal(4, movement.Quantity);
        Assert.Equal(context.LotId, movement.LotId);
        Assert.Equal(context.RoomId, movement.FromSpaceId);
        Assert.Null(movement.ToSpaceId);
        Assert.Equal("Préstamo a Ana", movement.Reason);
        Assert.Equal(_user_id, movement.UserId);
    }

    [Fact]
    public async Task LendItem_FullQuantity_LeavesTheLotDepleted()
    {
        var context = await CreateStockAsync(quantity: 5);
        var contact_id = await CreateContactAsync();

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            contact_id,
            5,
            new DateOnly(2026, 11, 30)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var lot = await _db_context.StockLots.FindAsync(context.LotId);
        Assert.NotNull(lot);
        Assert.Equal(0, lot.Quantity);
        Assert.Equal(StockLotStatus.Depleted, lot.Status);
    }

    [Fact]
    public async Task LendItem_QuantityGreaterThanTheLot_FailsWithoutChanges()
    {
        var context = await CreateStockAsync(quantity: 5);
        var contact_id = await CreateContactAsync();

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            contact_id,
            6,
            new DateOnly(2026, 11, 30)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidQuantity", result.Error!.Code);
        Assert.Empty(await _db_context.Loans.ToListAsync());
        var lot = await _db_context.StockLots.FindAsync(context.LotId);
        Assert.Equal(5, lot!.Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task LendItem_InvalidQuantity_Fails(decimal quantity)
    {
        var context = await CreateStockAsync(quantity: 5);
        var contact_id = await CreateContactAsync();

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            contact_id,
            quantity,
            new DateOnly(2026, 11, 30)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidQuantity", result.Error!.Code);
    }

    [Fact]
    public async Task LendItem_UnknownLot_Fails()
    {
        var contact_id = await CreateContactAsync();

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            Guid.NewGuid(),
            contact_id,
            1,
            new DateOnly(2026, 11, 30)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.LotNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task LendItem_UnknownContact_Fails()
    {
        var context = await CreateStockAsync(quantity: 5);

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            Guid.NewGuid(),
            1,
            new DateOnly(2026, 11, 30)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.ContactNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task LendItem_ExpectedReturnDateBeforeToday_FailsWithoutChanges()
    {
        var context = await CreateStockAsync(quantity: 5);
        var contact_id = await CreateContactAsync();

        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            context.LotId,
            contact_id,
            1,
            new DateOnly(2026, 11, 11)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.InvalidExpectedReturnDate", result.Error!.Code);
        Assert.Empty(await _db_context.Loans.ToListAsync());
        Assert.Empty(await _db_context.StockMovements.ToListAsync());
        var lot = await _db_context.StockLots.FindAsync(context.LotId);
        Assert.Equal(5, lot!.Quantity);
    }

    // --- CU-52: ReturnLoan ---

    [Fact]
    public async Task ReturnLoan_RestoresTheStockInTheChosenSpace()
    {
        var context = await CreateStockAsync(quantity: 10, expiry_date: new DateOnly(2027, 1, 1));
        var contact_id = await CreateContactAsync();
        var loan_id = await LendAsync(context.LotId, contact_id, 4);

        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ReturnLoanCommand(loan_id, context.OtherRoomId));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var returned_lot = await _db_context.StockLots.FindAsync(result.Value);
        Assert.NotNull(returned_lot);
        Assert.Equal(context.ItemId, returned_lot.ItemId);
        Assert.Equal(context.OtherRoomId, returned_lot.SpaceId);
        Assert.Equal(4, returned_lot.Quantity);
        Assert.Equal(new DateOnly(2027, 1, 1), returned_lot.ExpiryDate);
        Assert.Equal(StockLotStatus.Active, returned_lot.Status);

        var loan = await _db_context.Loans.FindAsync(loan_id);
        Assert.NotNull(loan);
        Assert.Equal(LoanStatus.Returned, loan.Status);
        Assert.Equal(_clock.UtcNow, loan.ReturnedAtUtc!.Value);

        var movement = await _db_context.StockMovements
            .SingleAsync(item => item.Type == StockMovementType.LoanReturn);
        Assert.Equal(4, movement.Quantity);
        Assert.Equal(returned_lot.Id, movement.LotId);
        Assert.Null(movement.FromSpaceId);
        Assert.Equal(context.OtherRoomId, movement.ToSpaceId);
        Assert.Equal(_user_id, movement.UserId);
    }

    [Fact]
    public async Task ReturnLoan_MergesWithAnExistingLot()
    {
        var context = await CreateStockAsync(quantity: 10, expiry_date: new DateOnly(2027, 1, 1));
        var contact_id = await CreateContactAsync();
        var loan_id = await LendAsync(context.LotId, contact_id, 3);

        var add_handler = new AddStockHandler(_db_context, _current_user, _clock);
        var add_result = await add_handler.HandleAsync(new AddStockCommand(
            context.ItemId,
            context.OtherRoomId,
            2,
            new DateOnly(2027, 1, 1)));
        Assert.True(add_result.IsSuccess, add_result.Error?.Message);

        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ReturnLoanCommand(loan_id, context.OtherRoomId));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var destination_lots = await _db_context.StockLots
            .Where(lot => lot.ItemId == context.ItemId && lot.SpaceId == context.OtherRoomId)
            .ToListAsync();
        var destination_lot = Assert.Single(destination_lots);
        Assert.Equal(result.Value, destination_lot.Id);
        Assert.Equal(5, destination_lot.Quantity);
    }

    [Fact]
    public async Task ReturnLoan_WithoutTheSourceLot_RestoresWithoutExpiry()
    {
        var context = await CreateStockAsync(quantity: 10, expiry_date: new DateOnly(2027, 1, 1));
        var contact_id = await CreateContactAsync();
        var loan_id = await LendAsync(context.LotId, contact_id, 4);

        var source_lot = await _db_context.StockLots.FindAsync(context.LotId);
        source_lot!.Delete(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ReturnLoanCommand(loan_id, context.OtherRoomId));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var returned_lot = await _db_context.StockLots.FindAsync(result.Value);
        Assert.NotNull(returned_lot);
        Assert.Null(returned_lot.ExpiryDate);
        Assert.Equal(4, returned_lot.Quantity);
    }

    [Fact]
    public async Task ReturnLoan_AlreadyReturned_Fails()
    {
        var context = await CreateStockAsync(quantity: 10);
        var contact_id = await CreateContactAsync();
        var loan_id = await LendAsync(context.LotId, contact_id, 4);

        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new ReturnLoanCommand(loan_id, context.OtherRoomId));

        var result = await handler.HandleAsync(new ReturnLoanCommand(loan_id, context.OtherRoomId));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.AlreadyReturned", result.Error!.Code);
    }

    [Fact]
    public async Task ReturnLoan_UnknownLoan_Fails()
    {
        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new ReturnLoanCommand(Guid.NewGuid(), Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task ReturnLoan_UnknownSpace_Fails()
    {
        var context = await CreateStockAsync(quantity: 10);
        var contact_id = await CreateContactAsync();
        var loan_id = await LendAsync(context.LotId, contact_id, 4);

        var handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ReturnLoanCommand(loan_id, Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Loan.SpaceNotFound", result.Error!.Code);
    }

    // --- CU-53: ListLoans ---

    [Fact]
    public async Task ListLoans_ReturnsTheLoansWithNamesAndOverdueState()
    {
        var rice = await CreateStockAsync(quantity: 5);
        var rice_contact = await CreateContactAsync("Ana");
        await LendAsync(rice.LotId, rice_contact, 1, new DateOnly(2026, 11, 15));

        var flour = await CreateStockAsync(quantity: 5, item_name: "Harina");
        var flour_contact = await CreateContactAsync("Beto");
        await LendAsync(flour.LotId, flour_contact, 2, new DateOnly(2026, 11, 25));

        _clock.UtcNow = _clock.UtcNow.AddDays(10);

        var handler = new ListLoansHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new ListLoansQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Arroz", result.Value[0].ItemName);
        Assert.Equal("Ana", result.Value[0].ContactName);
        Assert.Equal(LoanStatus.Overdue, result.Value[0].Status);
        Assert.True(result.Value[0].IsOverdue);
        Assert.Equal("Harina", result.Value[1].ItemName);
        Assert.Equal(LoanStatus.Open, result.Value[1].Status);
        Assert.False(result.Value[1].IsOverdue);
    }

    [Fact]
    public async Task ListLoans_FiltersByStatus()
    {
        var rice = await CreateStockAsync(quantity: 5);
        var contact_id = await CreateContactAsync();
        var open_loan_id = await LendAsync(rice.LotId, contact_id, 1, new DateOnly(2026, 12, 1));
        var returned_loan_id = await LendAsync(rice.LotId, contact_id, 1, new DateOnly(2026, 12, 2));

        var return_handler = new ReturnLoanHandler(_db_context, _current_user, _clock);
        await return_handler.HandleAsync(new ReturnLoanCommand(returned_loan_id, rice.OtherRoomId));

        var handler = new ListLoansHandler(_db_context, _clock);

        var returned = await handler.HandleAsync(new ListLoansQuery(LoanStatus.Returned));
        Assert.True(returned.IsSuccess);
        var returned_loan = Assert.Single(returned.Value!);
        Assert.Equal(returned_loan_id, returned_loan.Id);
        Assert.Equal(LoanStatus.Returned, returned_loan.Status);

        var open = await handler.HandleAsync(new ListLoansQuery(LoanStatus.Open));
        Assert.True(open.IsSuccess);
        var open_loan = Assert.Single(open.Value!);
        Assert.Equal(open_loan_id, open_loan.Id);
    }

    [Fact]
    public async Task ListLoans_WithoutLoans_ReturnsAnEmptyList()
    {
        var handler = new ListLoansHandler(_db_context, _clock);

        var result = await handler.HandleAsync(new ListLoansQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    // --- Consultas de apoyo para la pantalla de préstamos ---

    [Fact]
    public async Task ListContacts_OrdersByName()
    {
        var handler = new CreateContactHandler(_db_context);
        await handler.HandleAsync(new CreateContactCommand("Zoe"));
        await handler.HandleAsync(new CreateContactCommand("Ana"));

        var result = await new ListContactsHandler(_db_context)
            .HandleAsync(new ListContactsQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Ana", result.Value[0].Name);
        Assert.Equal("Zoe", result.Value[1].Name);
    }

    [Fact]
    public async Task ListLendableLots_ReturnsLotsWithUnitAndLocation()
    {
        var context = await CreateStockAsync(quantity: 7, expiry_date: new DateOnly(2027, 1, 1));

        var result = await new ListLendableLotsHandler(_db_context)
            .HandleAsync(new ListLendableLotsQuery());

        Assert.True(result.IsSuccess);
        var lot = Assert.Single(result.Value!);
        Assert.Equal(context.LotId, lot.LotId);
        Assert.Equal(context.ItemId, lot.ItemId);
        Assert.Equal("Arroz", lot.ItemName);
        Assert.Equal(UnitOfMeasure.Unit, lot.Unit);
        Assert.Equal(7, lot.Quantity);
        Assert.Equal(new DateOnly(2027, 1, 1), lot.ExpiryDate);
        Assert.Contains("Casa", lot.LocationPath);
    }

    [Fact]
    public async Task ListLendableLots_ExcludesDepletedLots()
    {
        var context = await CreateStockAsync(quantity: 2);
        var contact_id = await CreateContactAsync();
        await LendAsync(context.LotId, contact_id, 2);

        var result = await new ListLendableLotsHandler(_db_context)
            .HandleAsync(new ListLendableLotsQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task ListLendableLots_WithoutStock_ReturnsAnEmptyList()
    {
        var result = await new ListLendableLotsHandler(_db_context)
            .HandleAsync(new ListLendableLotsQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    // --- Helpers ---

    private sealed record StockContext(
        Guid RoomId,
        Guid OtherRoomId,
        Guid ItemId,
        Guid LotId);

    private async Task<StockContext> CreateStockAsync(
        decimal quantity,
        string item_name = "Arroz",
        DateOnly? expiry_date = null)
    {
        var home_id = await CreateSpaceAsync(SpaceType.Home, "Casa");
        var room_id = await CreateSpaceAsync(SpaceType.Room, $"Cocina {Guid.NewGuid():N}", home_id);
        var other_room_id = await CreateSpaceAsync(SpaceType.Room, $"Despensa {Guid.NewGuid():N}", home_id);
        var category_id = await CreateCategoryAsync($"Comida {Guid.NewGuid():N}");

        var creation = Item.Create(
            _household_id,
            category_id,
            item_name,
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            room_id,
            quantity,
            expiry_date,
            null,
            null,
            null);
        var item_creation = creation.Value!;
        await _db_context.Items.AddAsync(item_creation.Item);
        await _db_context.StockLots.AddAsync(item_creation.FirstLot);
        await _db_context.SaveChangesAsync();

        return new StockContext(room_id, other_room_id, item_creation.Item.Id, item_creation.FirstLot.Id);
    }

    private async Task<Guid> CreateSpaceAsync(SpaceType type, string name, Guid? parent_id = null)
    {
        SpaceType? parent_type = null;
        if (parent_id is Guid parent_guid)
        {
            var parent = await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == parent_guid);
            parent_type = parent?.Type;
        }

        var result = Space.Create(_household_id, type, name, parent_type, parent_id);
        var space = result.Value!;
        await _db_context.Spaces.AddAsync(space);
        await _db_context.SaveChangesAsync();
        return space.Id;
    }

    private async Task<Guid> CreateCategoryAsync(string name)
    {
        var result = Category.Create(_household_id, name, "box", "#4F8CFF", false, 14);
        var category = result.Value!;
        await _db_context.Categories.AddAsync(category);
        await _db_context.SaveChangesAsync();
        return category.Id;
    }

    private async Task<Guid> CreateContactAsync(string name = "Ana")
    {
        var handler = new CreateContactHandler(_db_context);
        var result = await handler.HandleAsync(new CreateContactCommand(name));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Id;
    }

    private async Task<Guid> LendAsync(
        Guid lot_id,
        Guid contact_id,
        decimal quantity,
        DateOnly? expected_return_date = null)
    {
        var handler = new LendItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new LendItemCommand(
            lot_id,
            contact_id,
            quantity,
            expected_return_date ?? new DateOnly(2026, 11, 30)));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
