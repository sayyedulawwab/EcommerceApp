using System.Net;

namespace Ecommerce.IntegrationTests.Helpers;

internal static class AdminOrderData
{
    // step is pack, ship, deliver or cancel.
    public static Task<HttpResponseMessage> StepAsync(HttpClient admin, Guid orderId, string step)
    {
        return admin.PostAsync($"/api/v1/admin/orders/{orderId}/{step}", null, TestContext.Current.CancellationToken);
    }

    public static async Task MoveAsync(HttpClient admin, Guid orderId, params string[] steps)
    {
        foreach (string step in steps)
        {
            HttpResponseMessage response = await StepAsync(admin, orderId, step);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }
}
