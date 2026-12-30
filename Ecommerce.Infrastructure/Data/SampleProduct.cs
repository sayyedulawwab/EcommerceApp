using Ecommerce.Domain.Products;

namespace Ecommerce.Infrastructure.Data;

public sealed record SampleProduct(Product Product, ProductImage Picture, string PicturePath);
