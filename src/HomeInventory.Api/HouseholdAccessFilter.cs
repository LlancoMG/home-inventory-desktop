using HomeInventory.Application.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Api;

/// <summary>
/// Impide que un token de un hogar consulte o modifique los datos de otro.
/// El hogar del token debe coincidir con el hogar del contexto de datos.
/// </summary>
internal sealed class HouseholdAccessFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var db_context = context.HttpContext.RequestServices.GetService<IAppDbContext>();
        if (db_context is null)
        {
            return await next(context);
        }

        var current_user = context.HttpContext.RequestServices.GetService<ICurrentUser>();
        if (current_user is null ||
            current_user.HouseholdId == Guid.Empty ||
            current_user.HouseholdId != db_context.HouseholdId)
        {
            return ApiProblemDetails.FromStatusCode(
                StatusCodes.Status403Forbidden,
                context.HttpContext.Request.Path);
        }

        return await next(context);
    }
}
