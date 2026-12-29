using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Users;
public static class UserErrors
{
    public static readonly Error AlreadyExists = new(
        "User.AlreadyExists",
        "User with provided email already exists",
        HttpStatusCode.Conflict);

    public static readonly Error NotFound = new(
        "User.NotFound",
        "The user with the specified identifier was not found",
        HttpStatusCode.NotFound);

    public static readonly Error InvalidCredentials = new(
        "User.InvalidCredentials",
        "The provided credentials were invalid",
        HttpStatusCode.Unauthorized);

    public static readonly Error InvalidRefreshToken = new(
        "User.InvalidRefreshToken",
        "The refresh token is invalid, expired or already used",
        HttpStatusCode.Unauthorized);

    public static readonly Error NoLongerExists = new(
        "User.NoLongerExists",
        "The signed-in user no longer exists",
        HttpStatusCode.Unauthorized);
}
