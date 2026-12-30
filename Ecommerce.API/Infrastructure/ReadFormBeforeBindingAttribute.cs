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
            // Anything else means the form itself is broken.
            catch (Exception exception) when (exception is InvalidDataException or IOException and not BadHttpRequestException)
            {
                context.Result = RequestErrors.InvalidBody.ToActionResult();

                return;
            }
        }

        await next();
    }
}
