using System.Globalization;
using Bogus;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure.Auth;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Data;

// Accounts and coupons for a developer. Products and categories come from SampleCatalogSeeder.
public static class DataSeeder
{
    public static void SeedData(ApplicationDbContext context)
    {
        var faker = new Faker();
        // One hash for every seeded user: bcrypt is slow on purpose, and the dev password is the same for all of them.
        var authService = new AuthService(Options.Create(new PasswordHashingOptions()));
        string passwordHash = authService.HashPassword("test1234");

        // Seed users
        for (int i = 0; i < 10; i++)
        {
            FirstName firstName = FirstName.Create(faker.Person.FirstName).Value;
            LastName lastName = LastName.Create(faker.Person.LastName).Value;
            Domain.Users.Email email = Domain.Users.Email.Create(faker.Internet.Email(uniqueSuffix: i.ToString(CultureInfo.InvariantCulture))).Value;

            bool isAdmin = faker.Random.Bool();

            var newUser = User.Create(firstName, lastName, email, passwordHash, isAdmin);

            context.Set<User>().Add(newUser);
        }

        // Fixed accounts, so a developer can sign in as each role.
        foreach ((string emailAddress, bool isAdmin) in new[] { ("admin@ecommerce.test", true), ("customer@ecommerce.test", false) })
        {
            context.Set<User>().Add(User.Create(
                FirstName.Create(isAdmin ? "Admin" : "Customer").Value,
                LastName.Create("User").Value,
                Domain.Users.Email.Create(emailAddress).Value,
                passwordHash,
                isAdmin));
        }

        // Seed coupons.
        DateTime now = DateTime.UtcNow;

        context.Set<Coupon>().AddRange(
            Coupon.Create(CouponCode.Create("WELCOME10").Value, 10, now, now.AddMonths(3), 1000, now).Value,
            Coupon.Create(CouponCode.Create("FLASH25").Value, 25, now, now.AddDays(2), 50, now).Value);

        context.SaveChanges();
    }
}
