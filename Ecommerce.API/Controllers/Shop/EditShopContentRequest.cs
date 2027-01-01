using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Shop;

// PUT replaces the whole content, so every field must be sent.
public record EditShopContentRequest
{
    [JsonRequired] public required string Name { get; init; }
    [JsonRequired] public required string Headline { get; init; }
    [JsonRequired] public required string FooterText { get; init; }
    [JsonRequired] public required string AboutPage { get; init; }
    [JsonRequired] public required string DeliveryPage { get; init; }
    [JsonRequired] public required string ReturnsPage { get; init; }
    // The version of the content when it was opened. The save is refused when it was saved again since.
    [JsonRequired] public uint Version { get; init; }
    // Must be sent, and is null for no picture: a forgotten field would otherwise delete the pictures.
    [JsonRequired] public EditOpeningPictureRequest? OpeningPicture { get; init; }
}
