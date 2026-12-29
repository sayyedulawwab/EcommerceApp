using Ecommerce.Domain.Users;

namespace Ecommerce.IntegrationTests.Helpers;

internal static class UserData
{
    // Pass a real hash (IAuthService.HashPassword) when the test logs in as this user.
    public static User Create(string email = "customer@example.com", string passwordHash = "passwordHash", bool isAdmin = false)
    {
        return User.Create(
            FirstName.Create("Test").Value,
            LastName.Create("Customer").Value,
            Email.Create(email).Value,
            passwordHash,
            isAdmin);
    }
}
