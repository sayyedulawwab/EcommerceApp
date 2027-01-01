using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Payments;

// An HTTPS server on this machine that answers as the SSLCommerz sandbox does. The app's own gateway class talks
// to it: its handler only connects here when it asks for the sandbox, so no test reaches the network.
internal sealed class FakeSslCommerz : IAsyncDisposable
{
    public const string PageUrl = "https://sandbox.sslcommerz.com/gwprocess/v4/gw.php?Q=PAY&SESSIONKEY=ABC123";

    private readonly X509Certificate2 _certificate = CreateCertificate();

    private WebApplication? _server;

    private int _port;

    public ConcurrentQueue<(string Method, string Path, Dictionary<string, string> Fields)> Requests { get; } = new();

    // The answer to a request for a payment page.
    public (int Status, string Body, string? Location) Session { get; set; } = (200, Json(new { status = "SUCCESS", GatewayPageURL = PageUrl }), null);

    // The answer to a question about a payment, by its reference.
    public Func<string, (int Status, string Body)> Query { get; set; } = _ => (200, Found());

    public string ContentType { get; set; } = "application/json";

    // Takes requests and never answers them.
    public bool IsSilent { get; set; }

    public static string Json(object value) => JsonSerializer.Serialize(value);

    public static string Found(params object[] entries) =>
        Json(new { APIConnect = "DONE", no_of_trans_found = entries.Length, element = entries });

    // One try to pay, as the gateway writes it: numbers as text.
    public static object Entry(
        string reference,
        string status = "VALID",
        string amount = "400.00",
        string currency = "BDT",
        string risk = "0",
        string bankId = "BANK1") =>
        new
        {
            status,
            tran_id = reference,
            val_id = "VAL" + bankId,
            bank_tran_id = bankId,
            currency_type = currency,
            currency_amount = amount,
            risk_level = risk,
        };

    // Nothing listens any more, as when the gateway is down.
    public Task StopAsync() => _server!.StopAsync(TestContext.Current.CancellationToken);

    public async Task StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(_certificate)));

        _server = builder.Build();
        _server.Run(AnswerAsync);

        await _server.StartAsync();

        _port = new Uri(_server.Urls.First()).Port;
    }

    public void Redirect(SocketsHttpHandler handler)
    {
        handler.UseProxy = false;
        handler.ConnectCallback = async (context, cancellationToken) =>
        {
            Assert.Equal("sandbox.sslcommerz.com", context.DnsEndPoint.Host);

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(IPAddress.Loopback, _port, cancellationToken);

            return new NetworkStream(socket, ownsSocket: true);
        };
        // Trusts this server's certificate and no other.
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, certificate, _, _) => certificate?.GetCertHashString() == _certificate.GetCertHashString();
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _certificate.Dispose();
    }

    private async Task AnswerAsync(HttpContext context)
    {
        Dictionary<string, string> fields = context.Request.HasFormContentType
            ? (await context.Request.ReadFormAsync(context.RequestAborted)).ToDictionary(field => field.Key, field => field.Value.ToString())
            : context.Request.Query.ToDictionary(field => field.Key, field => field.Value.ToString());

        Requests.Enqueue((context.Request.Method, context.Request.Path.Value!, fields));

        if (IsSilent)
        {
            await Task.Delay(Timeout.Infinite, context.RequestAborted);
        }

        (int status, string body, string? location) = Session;

        if (context.Request.Path == "/validator/api/merchantTransIDvalidationAPI.php")
        {
            (status, body) = Query(fields["tran_id"]);
            location = null;
        }

        context.Response.StatusCode = status;

        if (location is not null)
        {
            context.Response.Headers.Location = location;
        }

        context.Response.ContentType = ContentType;
        await context.Response.WriteAsync(body, context.RequestAborted);
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=sandbox.sslcommerz.com", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        // Windows can't use a key that only lives in memory for a TLS server, so the certificate is loaded again.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
    }
}
