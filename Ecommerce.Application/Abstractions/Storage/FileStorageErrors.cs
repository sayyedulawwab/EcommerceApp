using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Application.Abstractions.Storage;

public static class FileStorageErrors
{
    public static readonly Error NotFound = Error.NotFound("FileStorage.NotFound", "The file was not found.");

    public static readonly Error Unavailable =
        new("FileStorage.Unavailable", "File storage is unavailable.", HttpStatusCode.ServiceUnavailable);
}
