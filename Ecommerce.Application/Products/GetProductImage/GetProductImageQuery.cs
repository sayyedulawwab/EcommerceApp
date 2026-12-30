using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;

namespace Ecommerce.Application.Products.GetProductImage;

// The picture's file, opened for reading. The caller disposes it.
public record GetProductImageQuery(Guid ImageId) : IQuery<StoredFile>;
