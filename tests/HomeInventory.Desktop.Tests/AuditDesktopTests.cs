using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Security;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class AuditDesktopTests
{
    [Fact]
    public async Task AuditViewModel_AdministratorSeesChangesAndFilters()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "clave1234");
        await session.LoginAsync("ana", "clave1234");
        var service = new InventoryService(context.Database, session);
        var created = await service.CreateSpaceAsync(
            new CreateSpaceCommand(SpaceType.Home, "Casa de campo", Width: 100, Height: 100, Depth: 100, Color: "#224488"));
        Assert.True(created.IsSuccess);

        var view_model = new AuditViewModel(session.ListAuditEntriesAsync, session.GetMembersAsync);
        await view_model.InitializeAsync();

        Assert.Contains(view_model.Users, option => option.Label == "Ana");
        Assert.False(view_model.IsEmpty);
        Assert.False(view_model.HasError);
        Assert.NotNull(view_model.SelectedEntry);
        var space_row = Assert.Single(view_model.Entries, row => row.Entry.EntityName == "Casa de campo");
        Assert.Equal("Espacio · Casa de campo", space_row.EntityLabel);
        Assert.Equal("Ana", space_row.UserName);
        Assert.Equal("Creación", space_row.ActionName);
        Assert.True(space_row.HasChanges);
        Assert.Contains(space_row.Changes, change => change.Field == "Nombre" && change.NewValue == "Casa de campo" && change.OldValue == "—");

        view_model.SelectedEntityType = view_model.EntityTypes.Single(option => option.Value == nameof(UserAccount));
        await view_model.RefreshAsync();
        Assert.All(view_model.Entries, row => Assert.Equal(nameof(UserAccount), row.Entry.EntityType));

        view_model.SearchText = "no-existe-en-la-auditoria";
        await view_model.RefreshAsync();
        Assert.True(view_model.IsEmpty);
        Assert.Equal("Sin cambios registrados", view_model.CountLabel);
        Assert.False(view_model.HasSelection);

        await view_model.ClearFiltersCommand.ExecuteAsync();
        Assert.Null(view_model.SelectedEntityType.Value);
        Assert.Equal(string.Empty, view_model.SearchText);
        Assert.False(view_model.IsEmpty);
    }

    [Fact]
    public async Task AuditViewModel_ReaderGetsAnErrorAndDatesAreValidated()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", null, "clave1234");
        var reader = (await session.RegisterAsync("lector", null, "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");
        await session.ChangeRoleAsync(reader.Id, UserRole.ReadOnly);
        await session.LoginAsync("lector", "clave1234");

        var view_model = new AuditViewModel(session.ListAuditEntriesAsync, session.GetMembersAsync);
        await view_model.RefreshAsync();
        Assert.True(view_model.HasError);
        Assert.Equal(RolePolicy.AdministratorRequired.Message, view_model.ErrorMessage);

        view_model.FromDate = new DateTime(2026, 12, 10);
        view_model.ToDate = new DateTime(2026, 12, 9);
        await view_model.RefreshAsync();
        Assert.Contains("posterior", view_model.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void AuditViewModel_BuildQuery_CoversWholeLocalDays()
    {
        var view_model = new AuditViewModel(
            (_, _) => Task.FromResult(Result<IReadOnlyList<AuditEntryDto>>.Success([])),
            _ => Task.FromResult(Result<IReadOnlyList<HouseholdMemberDto>>.Success([])))
        {
            FromDate = new DateTime(2026, 12, 1),
            ToDate = new DateTime(2026, 12, 3),
            SearchText = "  leche  "
        };

        var query = view_model.BuildQuery();

        Assert.Equal(new DateTime(2026, 12, 1), query.FromUtc!.Value.ToLocalTime().DateTime);
        Assert.Equal(new DateTime(2026, 12, 4).AddTicks(-1), query.ToUtc!.Value.ToLocalTime().DateTime);
        Assert.Equal("leche", query.Text);
        Assert.Null(query.EntityType);
        Assert.Null(query.UserId);
    }

    [Fact]
    public void AuditRowViewModel_WithoutChanges_ShowsPlaceholders()
    {
        var row = new AuditRowViewModel(new AuditEntryDto(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null,
            AuditNames.system_user,
            "Item",
            "Artículo",
            Guid.NewGuid(),
            string.Empty,
            AuditAction.Deleted,
            "Eliminación",
            []));

        Assert.Equal("Artículo", row.EntityLabel);
        Assert.False(row.HasChanges);
        Assert.Equal("Sin detalle de campos.", row.Summary);
    }

    /// <summary>
    /// La auditoría se abre desde su propio botón de la barra superior (panel)
    /// y ya no desde «Seguridad y respaldo», por pedido del usuario.
    /// </summary>
    [Fact]
    public async Task AuditWindow_AndAuditPanel_ShowTheViewer_AndSecurityPanelNoLongerLinksIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "clave1234");
        await session.LoginAsync("ana", "clave1234");
        var security = new SecurityService(context.Database);

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var window = AuditWindow.Create(session);
            await window.ViewModel.InitializeAsync();
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1040, 700));
            content.Arrange(new Rect(0, 0, 1040, 700));
            content.UpdateLayout();
            Assert.True(content.ActualHeight > 0);
            Assert.Same(window.ViewModel, window.DataContext);
            Assert.False(((ListView)window.FindName("EntriesList")).Items.IsEmpty);
            window.Close();

            var audit_panel = AuditPanel.Create(session);
            await audit_panel.ViewModel.InitializeAsync();
            audit_panel.Measure(new Size(600, 700));
            audit_panel.Arrange(new Rect(0, 0, 600, 700));
            audit_panel.UpdateLayout();
            Assert.Same(audit_panel.ViewModel, audit_panel.DataContext);
            Assert.False(((ListBox)audit_panel.FindName("EntriesList")).Items.IsEmpty);

            var security_panel = new SecurityPanel(security, new FakeDialogService(), () => null, () => { }, null, session);
            await security_panel.RefreshMembersAsync();
            Assert.Null(security_panel.FindName("AuditSection"));
            Assert.Null(security_panel.FindName("OpenAuditButton"));
        });
    }
}
