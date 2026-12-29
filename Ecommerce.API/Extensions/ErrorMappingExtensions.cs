using System.Net;
using Ecommerce.API.Infrastructure;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Extensions;

public static class ErrorMappingExtensions
{
    // Every failure, from a Result or from an exception, gets the same RFC 9457 body.
    // "code" is the stable error name a client can match on; "detail" is for people.
    public static IActionResult ToActionResult(this Error error)
    {
        ApiProblemDetails problemDetails = error.ToProblemDetails();

        return new ObjectResult(problemDetails)
        {
            StatusCode = problemDetails.Status,
            ContentTypes = { "application/problem+json" }
        };
    }

    public static ApiProblemDetails ToProblemDetails(this Error error)
    {
        (int status, string title, string type) = error.Code switch
        {
            HttpStatusCode.BadRequest => (StatusCodes.Status400BadRequest, "Bad Request", "https://tools.ietf.org/html/rfc9110#section-15.5.1"),
            HttpStatusCode.Unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized", "https://tools.ietf.org/html/rfc9110#section-15.5.2"),
            HttpStatusCode.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden", "https://tools.ietf.org/html/rfc9110#section-15.5.4"),
            HttpStatusCode.NotFound => (StatusCodes.Status404NotFound, "Not Found", "https://tools.ietf.org/html/rfc9110#section-15.5.5"),
            HttpStatusCode.Conflict => (StatusCodes.Status409Conflict, "Conflict", "https://tools.ietf.org/html/rfc9110#section-15.5.10"),
            HttpStatusCode.RequestEntityTooLarge => (StatusCodes.Status413PayloadTooLarge, "Content Too Large", "https://tools.ietf.org/html/rfc9110#section-15.5.14"),
            HttpStatusCode.TooManyRequests => (StatusCodes.Status429TooManyRequests, "Too Many Requests", "https://tools.ietf.org/html/rfc6585#section-4"),
            HttpStatusCode.ServiceUnavailable => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable", "https://tools.ietf.org/html/rfc9110#section-15.6.4"),
            _ => (StatusCodes.Status500InternalServerError, "Server failure", "https://tools.ietf.org/html/rfc9110#section-15.6.1")
        };

        return new ApiProblemDetails
        {
            Status = status,
            Title = title,
            Type = type,
            Detail = error.Description,
            Code = error.Name,
            Errors = error is ValidationError validationError
                ? [.. validationError.Errors.Select(e => new ApiFieldError(e.Name, e.Description))]
                : null
        };
    }
}
