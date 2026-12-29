using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Users.GetCurrentUser;

public record GetCurrentUserQuery(Guid UserId) : IQuery<UserResponse>;
