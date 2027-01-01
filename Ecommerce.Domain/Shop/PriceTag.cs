using Ecommerce.Domain.Products;

namespace Ecommerce.Domain.Shop;

// Leads from a spot on the opening picture to a product. The position is in percent of the picture's width and
// height, and PhoneX and PhoneY are the spot on the phone picture. It holds no name and no price: those are read
// from the product each time, which may by then be gone.
public record PriceTag(ProductId ProductId, decimal X, decimal Y, decimal? PhoneX, decimal? PhoneY);
