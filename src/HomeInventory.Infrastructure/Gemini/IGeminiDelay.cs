namespace HomeInventory.Infrastructure.Gemini;

/// <summary>
/// Espera entre reintentos. Se inyecta para que las pruebas no duerman y para
/// poder verificar la política sin depender del reloj real.
/// </summary>
public interface IGeminiDelay
{
    Task WaitAsync(TimeSpan duration, CancellationToken cancellation_token);
}

public sealed class SystemGeminiDelay : IGeminiDelay
{
    public Task WaitAsync(TimeSpan duration, CancellationToken cancellation_token) =>
        Task.Delay(duration, cancellation_token);
}
