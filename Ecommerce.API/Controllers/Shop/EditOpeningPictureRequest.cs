using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Shop;

public record EditOpeningPictureRequest
{
    [JsonRequired] public Guid ImageId { get; init; }
    // Must be sent, and may be null: a forgotten field would otherwise delete the phone picture.
    [JsonRequired] public Guid? PhoneImageId { get; init; }
    [JsonRequired] public required List<EditPriceTagRequest> Tags { get; init; }
}

public record EditPriceTagRequest
{
    [JsonRequired] public Guid ProductId { get; init; }
    // Percent of the picture's width and height.
    [JsonRequired] public decimal X { get; init; }
    [JsonRequired] public decimal Y { get; init; }
    // Required with a phone picture, and left out or null without one.
    public decimal? PhoneX { get; init; }
    public decimal? PhoneY { get; init; }
}
