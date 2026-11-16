using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace HomeInventory.Desktop.Mvvm;

/// <summary>
/// Base mínima de MVVM. No se agregó CommunityToolkit.Mvvm para no incorporar
/// paquetes sin aprobación; la API es equivalente para propiedades y comandos.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? property_name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(property_name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? property_name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property_name));
}
