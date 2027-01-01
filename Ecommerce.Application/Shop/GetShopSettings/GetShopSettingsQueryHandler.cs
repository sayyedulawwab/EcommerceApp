using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Shop.GetShopSettings;
internal sealed class GetShopSettingsQueryHandler(IOptions<ShopOptions> options, IPaymentGateway gateway)
    : IQueryHandler<GetShopSettingsQuery, IReadOnlyList<MarketSettingsResponse>>
{
    public Task<Result<IReadOnlyList<MarketSettingsResponse>>> HandleAsync(GetShopSettingsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<MarketSettingsResponse> markets =
        [
            .. Market.All.Select(market => new MarketSettingsResponse()
            {
                Market = market.Name,
                Currency = market.Currency.Code,
                DeliveryFee = options.Value.DeliveryFeeFor(market),
                PaymentMethods = [.. MarketPaymentMethods.For(market, gateway.IsAvailable).Select(method => method.ToString())]
            })
        ];

        return Task.FromResult(Result.Success(markets));
    }
}
