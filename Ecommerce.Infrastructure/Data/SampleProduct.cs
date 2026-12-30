using Ecommerce.Domain.Products;

namespace Ecommerce.Infrastructure.Data;

public sealed record SampleProduct(Product Product, string PicturePath, ImageType PictureType);
