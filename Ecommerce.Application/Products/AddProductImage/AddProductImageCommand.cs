using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Products.AddProductImage;

// File is seekable and holds the whole upload. The caller disposes it.
public record AddProductImageCommand(Guid ProductId, Stream File) : ICommand<Guid>;
