using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Shop.EditShopContent;

// A null OpeningPicture removes the picture.
public record EditShopContentCommand(string Name, string Headline, string FooterText, string AboutPage, string DeliveryPage, string ReturnsPage, uint Version, OpeningPictureItem? OpeningPicture) : ICommand<Guid>;
