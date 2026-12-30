using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Products;
public static class ProductErrors
{
    public static readonly Error NotFound = new(
       "Product.NotFound",
       "The product with the specified identifier was not found",
       HttpStatusCode.NotFound);

    public static readonly Error InvalidPrice = new(
       "Product.InvalidPrice",
       "A product price must be greater than zero, with at most 2 decimal places and 16 digits before them",
       HttpStatusCode.BadRequest);

    public static readonly Error PriceRequired = new(
       "Product.PriceRequired",
       "The product needs a BDT price, a USD price or both",
       HttpStatusCode.BadRequest);

    // A product saved without either price can be shown and edited, but not sold.
    public static readonly Error NotPriced = new(
       "Product.NotPriced",
       "The product has no price, so it can't be ordered",
       HttpStatusCode.Conflict);

    public static readonly Error InvalidQuantity = new(
       "Product.InvalidQuantity",
       "The product stock quantity can't be negative",
       HttpStatusCode.BadRequest);

    public static readonly Error InvalidStockQuantity = new(
       "Product.InvalidStockQuantity",
       "The quantity of stock to remove must be greater than zero",
       HttpStatusCode.BadRequest);

    public static readonly Error InsufficientStock = new(
       "Product.InsufficientStock",
       "The product doesn't have enough stock for the requested quantity",
       HttpStatusCode.Conflict);

    public static readonly Error StockChanged = new(
       "Product.StockChanged",
       "The product's stock has changed since it was loaded. Reload it and try again",
       HttpStatusCode.Conflict);

    public static readonly Error TooManySpecifications = new(
       "Product.TooManySpecifications",
       "A product can have at most 20 specifications",
       HttpStatusCode.BadRequest);

    public static readonly Error DuplicateSpecification = new(
       "Product.DuplicateSpecification",
       "A product can't have two specifications with the same name, ignoring upper and lower case",
       HttpStatusCode.BadRequest);

    // Order lines keep a reference to the product, so deleting it would change customers' order history.
    public static readonly Error HasOrders = new(
       "Product.HasOrders",
       "The product can't be deleted because it has been ordered",
       HttpStatusCode.Conflict);
}
