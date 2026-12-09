namespace HomeInventory.Infrastructure.Gemini;

/// <summary>
/// Opciones del cliente de Gemini. La clave se entrega en memoria desde el
/// almacén de secretos y nunca se registra.
/// </summary>
public sealed record GeminiAssistantModelOptions
{
    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = GeminiAssistantModel.default_model;

    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public int MaximumConcurrentCalls { get; init; } = 2;

    public int RetryCount { get; init; } = 2;

    public TimeSpan InitialRetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ApiKey))
        {
            throw new ArgumentException(
                "La clave de Gemini es obligatoria.",
                nameof(ApiKey));
        }

        if (string.IsNullOrWhiteSpace(Model) ||
            Model.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not ('.' or '-' or '_')))
        {
            throw new ArgumentException(
                "El nombre del modelo de Gemini no es válido.",
                nameof(Model));
        }

        if (RequestTimeout <= TimeSpan.Zero || RequestTimeout > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentException(
                "El tiempo de espera debe estar entre 1 ms y 5 minutos.",
                nameof(RequestTimeout));
        }

        if (MaximumConcurrentCalls is < 1 or > 10)
        {
            throw new ArgumentException(
                "Las llamadas simultáneas deben estar entre 1 y 10.",
                nameof(MaximumConcurrentCalls));
        }

        if (RetryCount is < 0 or > 5)
        {
            throw new ArgumentException(
                "Los reintentos deben estar entre 0 y 5.",
                nameof(RetryCount));
        }

        if (InitialRetryDelay < TimeSpan.Zero ||
            InitialRetryDelay > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentException(
                "La espera inicial debe estar entre 0 y 30 segundos.",
                nameof(InitialRetryDelay));
        }
    }
}
