namespace HomeInventory.Api.Notifications;

/// <summary>
/// Configuración del evaluador periódico de alertas. Por defecto se ejecuta al
/// iniciar la aplicación y luego cada hora.
/// </summary>
public sealed record AlertEvaluationOptions
{
    public static readonly TimeSpan default_interval = TimeSpan.FromHours(1);

    public TimeSpan Interval { get; init; } = default_interval;

    public bool RunOnStartup { get; init; } = true;

    public void Validate()
    {
        if (Interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Interval),
                "El intervalo de evaluación debe ser mayor que cero.");
        }
    }
}
