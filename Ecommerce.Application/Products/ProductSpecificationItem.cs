namespace Ecommerce.Application.Products;

// One specification as the client sent it, in AddProductCommand and EditProductCommand.
public record ProductSpecificationItem(string Name, string Value);
