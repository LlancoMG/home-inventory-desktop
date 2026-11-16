using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace HomeInventory.Api;

/// <summary>
/// Traduce la <c>Version</c> del dominio a un ETag fuerte y lee la cabecera
/// <c>If-Match</c>. Un ETag ausente o <c>*</c> desactiva la comprobación, para
/// no romper a los clientes que todavía no envían concurrencia optimista.
/// </summary>
internal static class ApiConcurrency
{
    public const string ETagHeaderName = "ETag";
    public const string IfMatchHeaderName = "If-Match";

    public static string ToETag(long version) =>
        "\"" + version.ToString(CultureInfo.InvariantCulture) + "\"";

    public static bool TryReadIfMatch(
        HttpRequest request,
        out long? expected_version,
        out IResult? error)
    {
        expected_version = null;
        error = null;

        if (!request.Headers.TryGetValue(IfMatchHeaderName, out var header_values))
        {
            return true;
        }

        var raw_value = header_values.ToString().Trim();
        if (raw_value.Length == 0 || raw_value == "*")
        {
            return true;
        }

        if (raw_value.StartsWith("W/", StringComparison.Ordinal))
        {
            raw_value = raw_value[2..].Trim();
        }

        if (raw_value.Length >= 2 && raw_value[0] == '"' && raw_value[^1] == '"')
        {
            raw_value = raw_value[1..^1];
        }

        if (!long.TryParse(
                raw_value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var parsed_version) ||
            parsed_version < 1)
        {
            error = ApiProblemDetails.FromError(ApiErrors.InvalidIfMatch);
            return false;
        }

        expected_version = parsed_version;
        return true;
    }
}
