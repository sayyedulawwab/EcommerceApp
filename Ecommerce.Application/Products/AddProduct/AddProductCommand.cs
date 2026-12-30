using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Products.AddProduct;
public record AddProductCommand(string Name, string Description, decimal? PriceBdt, decimal? PriceUsd, int Quantity, Guid CategoryId, List<ProductSpecificationItem>? Specifications = null) : ICommand<Guid>;
