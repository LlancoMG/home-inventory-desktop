using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Panel desplegable de auditoría del hogar (solo administradores).</summary>
public partial class AuditPanel : UserControl
{
    private bool _is_loaded;

    public AuditPanel(AuditViewModel view_model)
    {
        ArgumentNullException.ThrowIfNull(view_model);
        InitializeComponent();
        ViewModel = view_model;
        DataContext = view_model;
    }

    public AuditViewModel ViewModel { get; }

    public static AuditPanel Create(SessionService session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new AuditPanel(new AuditViewModel(session.ListAuditEntriesAsync, session.GetMembersAsync));
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_is_loaded)
        {
            return;
        }

        _is_loaded = true;
        await ViewModel.InitializeAsync();
    }
}
