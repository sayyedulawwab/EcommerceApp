using System.Net;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Payments;

// The body limit is enforced by the web server, which the in-memory test server doesn't do, so this runs on Kestrel.
public sealed class PaymentCallbackSizeTests
{
    private readonly IntegrationTestFactory _factory;

    public PaymentCallbackSizeTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    // 404 is what a body within the limit gets here, where no gateway is set up.
    [Theory]
    [InlineData("return", 60, HttpStatusCode.NotFound)]
    [InlineData("return", 65, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData("ipn", 60, HttpStatusCode.NotFound)]
    [InlineData("ipn", 65, HttpStatusCode.RequestEntityTooLarge)]
    public async Task ReturnAndNotice_ShouldTakeAtMost64Kilobytes(string action, int kilobytes, HttpStatusCode expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        // A free port. Without this the derived factory listens on the default port, which may be in use.
        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder => builder.UseUrls("http://127.0.0.1:0"));
        factory.UseKestrel(0);
        factory.StartServer();
        // Starting a host seeds development data into an empty database: reset to remove it.
        await _factory.ResetDatabaseAsync();

        string address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        // The body is sent only after the server asks for it, so the client reads a refusal instead of failing to send.
        client.DefaultRequestHeaders.ExpectContinue = true;
        using var form = new FormUrlEncodedContent([new("tran_id", "unknown"), new("padding", new string('a', kilobytes * 1024))]);

        // Act
        HttpResponseMessage response = await client.PostAsync(
            $"/api/v1/payments/sslcommerz/{action}", form, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }
}
