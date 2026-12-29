using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shared;
public record Market
{
    public static readonly Error Unsupported = new("Market.Unsupported", "The market is not supported", HttpStatusCode.BadRequest);

    public static readonly Market Bangladesh = new("Bangladesh", Currency.Bdt);
    public static readonly Market International = new("International", Currency.Usd);

    private Market(string name, Currency currency)
    {
        Name = name;
        Currency = currency;
    }

    public string Name { get; }
    public Currency Currency { get; }

    public static readonly IReadOnlyCollection<Market> All =
    [
        Bangladesh,
        International
    ];

    public static Result<Market> FromName(string? name)
    {
        Market? market = All.FirstOrDefault(m => m.Name == name);

        if (market is null)
        {
            return Result.Failure<Market>(Unsupported);
        }

        return market;
    }
}
