using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;

namespace Ecommerce.Application.Shop.GetShopImage;

// The picture's file, opened for reading. The caller disposes it.
public record GetShopImageQuery(Guid ImageId) : IQuery<StoredFile>;
