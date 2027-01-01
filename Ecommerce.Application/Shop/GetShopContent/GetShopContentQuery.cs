using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Shop.GetShopContent;
public record GetShopContentQuery() : IQuery<ShopContentResponse>;
