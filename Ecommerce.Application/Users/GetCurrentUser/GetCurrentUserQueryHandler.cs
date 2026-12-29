using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Users.GetCurrentUser;

internal sealed class GetCurrentUserQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetCurrentUserQuery, UserResponse>
{
    public async Task<Result<UserResponse>> HandleAsync(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        User? user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(user => user.Id == new UserId(request.UserId), cancellationToken);

        if (user is null)
        {
            return Result.Failure<UserResponse>(UserErrors.NoLongerExists);
        }

        var userResponse = new UserResponse()
        {
            Id = user.Id.Value,
            FirstName = user.FirstName.Value,
            LastName = user.LastName.Value,
            Email = user.Email.Value,
            IsAdmin = user.IsAdmin
        };

        return userResponse;
    }
}
