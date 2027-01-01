using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

public static class ShopContentErrors
{
    public static readonly Error Changed = new(
        "Content.Changed",
        "Someone else saved the shop's content since you opened it. Reload it and try again",
        HttpStatusCode.Conflict);
}
