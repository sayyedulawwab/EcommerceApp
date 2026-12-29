using Ecommerce.API.Extensions;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// Gives the 401 and 403 of the authorization step the same body as every other error.
/// </summary>
internal sealed class AuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        // Runs the rest of the pipeline on success. Otherwise the authentication scheme sets the status
        // and headers such as WWW-Authenticate, and writes no body.
        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);

        if (authorizeResult.Succeeded || context.Response.HasStarted)
        {
            return;
        }

        Error error = authorizeResult.Forbidden ? RequestErrors.Forbidden : RequestErrors.Unauthenticated;

        await context.Response.WriteAsJsonAsync(
            error.ToProblemDetails(),
            options: null,
            contentType: "application/problem+json",
            context.RequestAborted);
    }
}
