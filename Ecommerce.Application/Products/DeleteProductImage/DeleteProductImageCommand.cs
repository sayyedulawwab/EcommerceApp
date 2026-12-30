using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Products.DeleteProductImage;

public record DeleteProductImageCommand(Guid ProductId, Guid ImageId) : ICommand;
