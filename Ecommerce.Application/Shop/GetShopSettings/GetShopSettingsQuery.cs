using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Shop.GetShopSettings;
public record GetShopSettingsQuery() : IQuery<IReadOnlyList<MarketSettingsResponse>>;
