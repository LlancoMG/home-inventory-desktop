using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Application.Loans;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Audit;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.09: calendario desplegable con los colores del tema, auditoría por
/// tandas («Cargar cambios más viejos») y borrado de préstamos devueltos.
/// </summary>
public sealed class CalendarAuditLoansTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Calendar_UsesThePanelBackground_AndThemeTextForTheDays(string theme_name)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var resources = new ResourceDictionary();
                resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri($"pack://application:,,,/HomeInventory.Desktop;component/Themes/{theme_name}.xaml")
                });
                resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/HomeInventory.Desktop;component/Themes/BaseStyles.xaml")
                });
                var calendar = new Calendar
                {
                    Style = (Style)resources["ThemedCalendar"],
                    DisplayDate = new DateTime(2026, 12, 1),
                    SelectedDate = new DateTime(2026, 12, 10)
                };
                var host = new Border { Child = calendar };
                host.Resources.MergedDictionaries.Add(resources);
                host.Measure(new Size(400, 400));
                host.Arrange(new Rect(0, 0, 400, 400));
                host.UpdateLayout();

                var panel_color = ((SolidColorBrush)resources["PanelBrush"]).Color;
                var text_color = ((SolidColorBrush)resources["TextBrush"]).Color;
                var accent_text_color = ((SolidColorBrush)resources["AccentTextBrush"]).Color;

                var item_border = FindDescendants<Border>(calendar)
                    .First(border => border.Background is SolidColorBrush { Color: var color } && color == panel_color);
                Assert.NotNull(item_border);

                var day_buttons = FindDescendants<CalendarDayButton>(calendar).ToList();
                Assert.NotEmpty(day_buttons);
                var normal_day = day_buttons.First(day => !day.IsInactive && !day.IsSelected && !day.IsToday);
                Assert.Equal(text_color, ((SolidColorBrush)normal_day.Foreground).Color);
                Assert.NotEqual(panel_color, ((SolidColorBrush)normal_day.Foreground).Color);

                var selected_day = day_buttons.Single(day => day.IsSelected && !day.IsInactive);
                Assert.Equal(accent_text_color, ((SolidColorBrush)selected_day.Foreground).Color);

                // El DatePicker usa el mismo calendario.
                var picker_style = (Style)resources[typeof(DatePicker)];
                Assert.Contains(
                    picker_style.Setters.OfType<Setter>(),
                    setter => setter.Property == DatePicker.CalendarStyleProperty && ReferenceEquals(setter.Value, resources["ThemedCalendar"]));
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public async Task Audit_LoadsTheNewestPage_AndThenOlderOnesOnDemand()
    {
        var now = DateTimeOffset.UtcNow;
        var all_entries = Enumerable.Range(0, 450)
            .Select(index => new AuditEntryDto(
                Guid.NewGuid(),
                now.AddMinutes(-index),
                null,
                AuditNames.system_user,
                "Item",
                "Artículo",
                Guid.NewGuid(),
                $"Artículo {index}",
                AuditAction.Updated,
                "Modificación",
                []))
            .ToList();
        var queries = new List<ListAuditEntriesQuery>();
        var view_model = new AuditViewModel(
            (query, _) =>
            {
                queries.Add(query);
                IReadOnlyList<AuditEntryDto> page = all_entries.Skip(query.Offset).Take(query.Limit).ToList();
                return Task.FromResult(Result<IReadOnlyList<AuditEntryDto>>.Success(page));
            },
            _ => Task.FromResult(Result<IReadOnlyList<HouseholdMemberDto>>.Success([])));

        await view_model.InitializeAsync();

        Assert.Equal(AuditViewModel.PageSize, view_model.Entries.Count);
        Assert.True(view_model.HasMore);
        Assert.True(view_model.LoadMoreCommand.CanExecute(null));
        Assert.Equal("200 cambios más recientes", view_model.CountLabel);
        Assert.Equal("Artículo 0", view_model.Entries[0].Entry.EntityName);

        await view_model.LoadMoreCommand.ExecuteAsync();
        Assert.Equal(400, view_model.Entries.Count);
        Assert.Equal("Artículo 200", view_model.Entries[200].Entry.EntityName);
        Assert.True(view_model.HasMore);

        await view_model.LoadMoreCommand.ExecuteAsync();
        Assert.Equal(450, view_model.Entries.Count);
        Assert.False(view_model.HasMore);
        Assert.False(view_model.LoadMoreCommand.CanExecute(null));
        Assert.Equal("450 cambios", view_model.CountLabel);
        Assert.Equal([0, 200, 400], queries.Select(query => query.Offset));

        // Cambiar los filtros vuelve a empezar desde los más nuevos.
        await view_model.RefreshAsync();
        Assert.Equal(AuditViewModel.PageSize, view_model.Entries.Count);
        Assert.Equal(0, queries[^1].Offset);
    }

    [Fact]
    public async Task Audit_HandlerSkipsTheAlreadyLoadedEntries()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new HomeInventory.Desktop.Services.SessionService(
            context.Database,
            new HomeInventory.Infrastructure.Security.Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "clave1234");
        await session.LoginAsync("ana", "clave1234");

        var first = await session.ListAuditEntriesAsync(new ListAuditEntriesQuery(Limit: 1), CancellationToken.None);
        var second = await session.ListAuditEntriesAsync(new ListAuditEntriesQuery(Limit: 1, Offset: 1), CancellationToken.None);
        var both = await session.ListAuditEntriesAsync(new ListAuditEntriesQuery(Limit: 2), CancellationToken.None);

        Assert.True(both.Value!.Count >= 2);
        Assert.Equal(both.Value[0].Id, Assert.Single(first.Value!).Id);
        Assert.Equal(both.Value[1].Id, Assert.Single(second.Value!).Id);
    }

    [Fact]
    public async Task ReturnedLoans_CanBeDeleted_OneByOneOrAllTogether_OpenOnesCannot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Taladro", quantity: 5);
        var contact = await context.Service.CreateContactAsync(new CreateContactCommand("Ana"));
        var lot = Assert.Single((await context.Service.GetLendableLotsAsync()).Value!);
        var due = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        var open = await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, due));
        var returned_ids = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            var loan = await context.Service.LendItemAsync(new LendItemCommand(lot.LotId, contact.Value!.Id, 1, due));
            Assert.True((await context.Service.ReturnLoanAsync(new ReturnLoanCommand(loan.Value, room_id))).IsSuccess);
            returned_ids.Add(loan.Value);
        }

        // Un préstamo vigente no se borra: primero hay que devolverlo.
        var refused = await context.Service.DeleteLoanAsync(new DeleteLoanCommand(open.Value));
        Assert.Equal(LoanErrors.NotReturned.Code, refused.Error?.Code);
        var missing = await context.Service.DeleteLoanAsync(new DeleteLoanCommand(Guid.NewGuid()));
        Assert.Equal(LoanErrors.LoanNotFound.Code, missing.Error?.Code);

        var confirmations = new Queue<bool>([false, true, true]);
        var asked = new List<string>();
        context.Clock.UtcNow = DateTimeOffset.UtcNow;
        var view_model = new LoansViewModel(context.Service, context.Clock, (title, message) =>
        {
            asked.Add(message);
            return confirmations.Dequeue();
        });
        await view_model.InitializeAsync();
        Assert.Equal(3, view_model.ReturnedCount);
        Assert.False(view_model.CanDeleteAllReturned);
        Assert.False(view_model.DeleteLoanCommand.CanExecute(view_model.Loans.Single(loan => loan.Id == open.Value)));

        var first_returned = view_model.Loans.First(loan => loan.IsReturned);
        Assert.True(view_model.DeleteLoanCommand.CanExecute(first_returned));

        // Se cancela la confirmación: no se borra nada.
        await view_model.DeleteLoanCommand.ExecuteAsync(first_returned);
        Assert.Equal(3, view_model.ReturnedCount);

        await view_model.DeleteLoanCommand.ExecuteAsync(first_returned);
        Assert.Equal(2, view_model.ReturnedCount);
        Assert.True(view_model.HasChanges);
        Assert.DoesNotContain(view_model.Loans, loan => loan.Id == first_returned.Id);

        view_model.IsReturnedFilter = true;
        Assert.True(view_model.CanDeleteAllReturned);
        await view_model.DeleteAllReturnedCommand.ExecuteAsync();

        Assert.Equal(0, view_model.ReturnedCount);
        Assert.False(view_model.CanDeleteAllReturned);
        Assert.Equal(1, view_model.OpenCount);
        Assert.Contains("los 2 préstamos devueltos", asked[^1], StringComparison.Ordinal);
        Assert.Equal("Se borraron 2 préstamos devueltos.", view_model.StatusMessage);

        // El stock devuelto queda en su lugar: solo se prestó el vigente.
        var lots = (await context.Service.GetLendableLotsAsync()).Value!;
        Assert.Equal(4, lots.Sum(candidate => candidate.Quantity));
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in FindDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
