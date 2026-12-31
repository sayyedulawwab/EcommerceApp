using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.API.Infrastructure;

// Errors about the HTTP request itself, found before a command or query runs.
internal static class RequestErrors
{
    public static readonly Error Unauthenticated = new(
        "Request.Unauthenticated",
        "You need to sign in to do this",
        HttpStatusCode.Unauthorized);

    public static readonly Error Forbidden = new(
        "Request.Forbidden",
        "You don't have permission to do this",
        HttpStatusCode.Forbidden);

    public static readonly Error TooLarge = new(
        "Request.TooLarge",
        "The request body is too large",
        HttpStatusCode.RequestEntityTooLarge);

    // For a body that can't be read and gives no field to point at.
    public static readonly Error InvalidBody = new(
        "Request.InvalidBody",
        "The request body is not valid JSON or a required field is missing",
        HttpStatusCode.BadRequest);
}
