using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Products.EditProduct;
public record EditProductCommand(Guid Id, string Name, string Description, decimal? PriceBdt, decimal? PriceUsd, int Quantity, int ExpectedQuantity, Guid CategoryId, List<ProductSpecificationItem>? Specifications = null) : ICommand<Guid>;
