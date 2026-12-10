using System.Windows;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Visor de auditoría del hogar (solo administradores).</summary>
public partial class AuditWindow : Window
{
    public AuditWindow(AuditViewModel view_model)
    {
        ArgumentNullException.ThrowIfNull(view_model);
        InitializeComponent();
        ViewModel = view_model;
        DataContext = view_model;
    }

    public AuditViewModel ViewModel { get; }

    public static AuditWindow Create(SessionService session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new AuditWindow(new AuditViewModel(session.ListAuditEntriesAsync, session.GetMembersAsync));
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await ViewModel.InitializeAsync();
}
