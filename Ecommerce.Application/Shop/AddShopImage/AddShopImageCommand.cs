using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Shop.AddShopImage;

// File is seekable and holds the whole upload. The caller disposes it.
public record AddShopImageCommand(Stream File) : ICommand<Guid>;
