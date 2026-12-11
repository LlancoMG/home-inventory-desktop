using System.Globalization;
using System.Text.Json.Serialization;

namespace HomeInventory.Application.Assistant;

/// <summary>Cada cuánto manda el bot los avisos del hogar por Telegram.</summary>
public enum AssistantNotificationFrequency
{
    /// <summary>El bot no manda avisos por su cuenta; se pueden consultar desde el chat.</summary>
    Off,

    /// <summary>Cada aviso nuevo al momento, más un resumen diario a la hora elegida.</summary>
    Instant,

    EveryHour,
    Every2Hours,
    Every3Hours,
    Every4Hours,
    Every6Hours,
    Every8Hours,
    Every12Hours,

    /// <summary>Un resumen por día a la hora elegida.</summary>
    Daily
}

/// <summary>
/// Horario de los avisos del bot (T-14.16): la frecuencia y la hora de inicio
/// (hora local). Los envíos periódicos caen a la hora de inicio y cada tantas
/// horas desde ahí; como todas las frecuencias dividen el día, los turnos se
/// repiten igual todos los días.
/// </summary>
public sealed record AssistantNotificationSchedule(AssistantNotificationFrequency Frequency, TimeOnly StartTime)
{
    public static readonly TimeOnly default_start_time = new(9, 0);

    /// <summary>Lo de siempre: al instante y resumen diario a las 9:00.</summary>
    public static AssistantNotificationSchedule Default { get; } =
        new(AssistantNotificationFrequency.Instant, default_start_time);

    [JsonIgnore]
    public bool IsOff => Frequency == AssistantNotificationFrequency.Off;

    [JsonIgnore]
    public bool IsInstant => Frequency == AssistantNotificationFrequency.Instant;

    /// <summary>Horas entre envíos, o <c>null</c> si no es un envío periódico.</summary>
    [JsonIgnore]
    public int? IntervalHours => Frequency switch
    {
        AssistantNotificationFrequency.EveryHour => 1,
        AssistantNotificationFrequency.Every2Hours => 2,
        AssistantNotificationFrequency.Every3Hours => 3,
        AssistantNotificationFrequency.Every4Hours => 4,
        AssistantNotificationFrequency.Every6Hours => 6,
        AssistantNotificationFrequency.Every8Hours => 8,
        AssistantNotificationFrequency.Every12Hours => 12,
        AssistantNotificationFrequency.Daily => 24,
        _ => null
    };

    [JsonIgnore]
    public bool IsPeriodic => IntervalHours is not null;

    /// <summary>
    /// Último turno de envío (hora local) en o antes de <paramref name="local_now"/>,
    /// o <c>null</c> si el horario no es periódico.
    /// </summary>
    public DateTime? LatestSlot(DateTime local_now)
    {
        if (IntervalHours is not { } hours)
        {
            return null;
        }

        var start_today = local_now.Date + StartTime.ToTimeSpan();
        var interval = TimeSpan.FromHours(hours);
        var steps = (long)Math.Floor((local_now - start_today).Ticks / (double)interval.Ticks);
        return start_today + TimeSpan.FromTicks(interval.Ticks * steps);
    }

    /// <summary>
    /// Verdadero si ya llegó un turno que todavía no se envió. Si la app se abre
    /// después de un turno, ese envío sale al iniciar (una sola vez).
    /// </summary>
    public bool IsSlotDue(DateTime local_now, DateTime? last_sent_local) =>
        LatestSlot(local_now) is { } slot && (last_sent_local is null || last_sent_local < slot);

    /// <summary>Texto para mostrar el horario en Ajustes.</summary>
    public string Describe()
    {
        var time = StartTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        return Frequency switch
        {
            AssistantNotificationFrequency.Off => "El bot no manda avisos por su cuenta.",
            AssistantNotificationFrequency.Instant => $"Cada aviso al momento y un resumen todos los días a las {time}.",
            AssistantNotificationFrequency.Daily => $"Un resumen de los avisos pendientes todos los días a las {time}.",
            _ => $"Un resumen de los avisos pendientes cada {IntervalHours} h, desde las {time}."
        };
    }

    /// <summary>Corrige valores guardados fuera de rango (archivo editado a mano o versión futura).</summary>
    public static AssistantNotificationSchedule Normalize(AssistantNotificationSchedule? schedule) =>
        schedule is null || !Enum.IsDefined(schedule.Frequency)
            ? Default
            : schedule with { StartTime = new TimeOnly(schedule.StartTime.Hour, schedule.StartTime.Minute) };
}
