using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Shop.EditShopContent;
public record EditShopContentCommand(string Name, string Headline, string FooterText, string AboutPage, string DeliveryPage, string ReturnsPage, uint Version) : ICommand<Guid>;
