using Ecommerce.API.Middleware;
using Ecommerce.Infrastructure;
using Ecommerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

namespace Ecommerce.API.Extensions;

public static class ApplicationBuilderExtensions
{
    // The document comes from Microsoft.AspNetCore.OpenApi at /openapi/v1.json. Swagger UI (/swagger) and
    // Scalar (/scalar) only render it. Both run on the API's origin, so the browser sends the auth cookies
    // after a login from the page, and both add the CSRF header that every state-changing request needs.
    public static IApplicationBuilder UseApiDocumentation(this WebApplication app)
    {
        app.MapOpenApi();

        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "Ecommerce API V1");
            options.UseRequestInterceptor($"(request) => {{ request.headers['{CsrfHeaderMiddleware.HeaderName}'] = '1'; return request; }}");
        });

        app.MapScalarApiReference(options => options
            .WithTitle("Ecommerce API")
            // On by default, and each talks to Scalar's own services: an AI chat, a toolbar that shares the
            // document and advertises hosting (both on localhost), and usage telemetry.
            .DisableAgent()
            .HideDeveloperTools()
            .DisableTelemetry()
            .AddPreferredSecuritySchemes(DependencyInjection.CsrfHeaderScheme)
            .AddApiKeyAuthentication(DependencyInjection.CsrfHeaderScheme, header => header.Value = "1"));

        return app;
    }
}
