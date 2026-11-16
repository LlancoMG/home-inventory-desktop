using HomeInventory.Application.Common;
using Microsoft.AspNetCore.Http;

namespace HomeInventory.Api;

/// <summary>
/// Obtiene el usuario y el hogar desde los claims del JWT validado.
/// El cliente nunca puede elegir el hogar mediante el cuerpo o la URL.
/// </summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _http_context_accessor;

    public HttpCurrentUser(IHttpContextAccessor http_context_accessor)
    {
        _http_context_accessor = http_context_accessor;
    }

    public Guid UserId => GetClaimGuid("sub");

    public Guid HouseholdId => GetClaimGuid("household_id");

    private Guid GetClaimGuid(string claim_type)
    {
        var value = _http_context_accessor.HttpContext?.User.FindFirst(claim_type)?.Value;
        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }
}
