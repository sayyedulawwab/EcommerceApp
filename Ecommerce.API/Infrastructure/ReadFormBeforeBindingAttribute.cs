using Ecommerce.API.Extensions;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// Reads an upload's form before model binding does. Model binding reports every failed read as a 400, also a
/// body over the size limit, which is a 413. It runs after authorization, so only an allowed caller's body is read.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ReadFormBeforeBindingAttribute : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        HttpRequest request = context.HttpContext.Request;

        if (request.HasFormContentType)
        {
            try
            {
                await request.ReadFormAsync(context.HttpContext.RequestAborted);
            }
            // A BadHttpRequestException carries its status, such as 413, and goes on to ExceptionHandler.
            // The rest is almost always a broken form, so the client gets a 400.
            catch (Exception exception) when (exception is InvalidDataException or IOException and not BadHttpRequestException)
            {
                // Logged because it can be the server's fault: a full temporary folder is an IOException too. An InvalidDataException
                // quotes the body, so only its type is logged.
#pragma warning disable S6667 // Passing an InvalidDataException would log what the client sent.
                context.HttpContext.RequestServices.GetRequiredService<ILogger<ReadFormBeforeBindingAttribute>>().LogWarning(
                    exception is IOException ? exception : null,
                    "Could not read the form of a request: {ExceptionType}",
                    exception.GetType().Name);
#pragma warning restore S6667

                context.Result = RequestErrors.InvalidBody.ToActionResult();

                return;
            }
        }

        await next();
    }
}
