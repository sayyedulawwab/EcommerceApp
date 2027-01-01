using System.Net.Http.Json;
using Ecommerce.API.Controllers;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.Application.Orders.GetOrderQuote;
using Ecommerce.Domain.Products;

namespace Ecommerce.IntegrationTests.Helpers;

internal static class OrderData
{
    public static PlaceOrderAddressRequest Address { get; } = new("Ayesha Rahman", "01700000000", "12 Lake Road", "Dhaka", "BD");

    // A cash order in Bangladesh, so its products need a BDT price. The total includes the delivery fee of 100.
    public static PlaceOrderRequest Request(decimal expectedTotal, params (Guid ProductId, int Quantity)[] items)
    {
        return new PlaceOrderRequest(
            "Bangladesh",
            [.. items.Select(item => new PlaceOrderProductRequest(item.ProductId, item.Quantity))],
            "CashOnDelivery",
            Address,
            expectedTotal,
            // A new order each time. A test of a repeat sends the same request again.
            Guid.CreateVersion7());
    }

    // Asks for the quote first and places at its total, as a shop does.
    public static async Task<HttpResponseMessage> TryPlaceAsync(HttpClient client, ProductId productId, int quantity, string? couponCode = null)
    {
        var quoteRequest = new GetOrderQuoteRequest("Bangladesh", [new GetOrderQuoteItemRequest(productId.Value, quantity)], couponCode);
        HttpResponseMessage quoteResponse = await client.PostAsJsonAsync("/api/v1/orders/quote", quoteRequest);
        quoteResponse.EnsureSuccessStatusCode();
        OrderQuoteResponse quote = (await quoteResponse.Content.ReadFromJsonAsync<OrderQuoteResponse>())!;

        PlaceOrderRequest request = Request(quote.Total, (productId.Value, quantity)) with { CouponCode = couponCode };

        return await client.PostAsJsonAsync("/api/v1/orders", request);
    }

    // Places an order through the API, so the order goes through the same rules as in production.
    public static async Task<Guid> PlaceAsync(HttpClient client, Product product, int quantity, string? couponCode = null)
    {
        HttpResponseMessage response = await TryPlaceAsync(client, product.Id, quantity, couponCode);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }
}

// The JSON shape of PagedList<T>, which can't be deserialized directly.
internal sealed record PagedResponse<T>(List<T> Items, int Page, int PageSize, long TotalCount, bool HasPreviousPage, bool HasNextPage);
