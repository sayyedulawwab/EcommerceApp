using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Emails;
using Ecommerce.Domain.Shop;
using Ecommerce.Infrastructure;
using Ecommerce.Infrastructure.Auth;
using Ecommerce.Infrastructure.Data;
using Ecommerce.Infrastructure.Payments;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Respawn;
using System.Security.Cryptography;
using StackExchange.Redis;
using System.Data.Common;
using System.Net.Http.Headers;
using Testcontainers.Azurite;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Ecommerce.IntegrationTests.Infrastructure;

public sealed class IntegrationTestFactory
    : WebApplicationFactory<Program>,
      IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    private readonly RedisContainer _redis;

    private readonly AzuriteContainer _azurite;

    // Floci, an S3 emulator.
    private readonly IContainer _floci;

    private const int FlociPort = 4566;

    private ConnectionMultiplexer _redisConnection = default!;

    private DatabaseReset _databaseReset = default!;

    private DbConnection _connection = default!;

    private ShopContent _migratedShopContent = default!;

    private const string SelectorScheme = "TestOrBearer";

    public const string CsrfHeaderName = "X-CSRF";

    public HttpClient Client { get; private set; } = default!;

    public FakeEmailService Emails { get; } = new();

    public string ConnectionString => _postgres.GetConnectionString();

    // The settings of a host that stores files in Floci instead of Azurite. Floci accepts any key.
    public Dictionary<string, string?> S3StorageSettings() => new()
    {
        ["Storage:Provider"] = "S3",
        ["Storage:S3:Bucket"] = "test-files",
        ["Storage:S3:Region"] = "us-east-1",
        ["Storage:S3:AccessKeyId"] = "test",
        ["Storage:S3:SecretAccessKey"] = "test",
        ["Storage:S3:ServiceUrl"] = $"http://{_floci.Hostname}:{_floci.GetMappedPublicPort(FlociPort)}"
    };

    public IntegrationTestFactory()
    {
        _postgres = new PostgreSqlBuilder("postgres:18.6")
            .WithDatabase("ecommerce")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        _redis = new RedisBuilder("redis:8.10.3")
            .Build();

        _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0")
            .Build();

        // Pinned by digest too, so what the tag points at can't change under the tests.
        _floci = new ContainerBuilder("floci/floci:2.7.0@sha256:a1e100040c3930a17ac3cf475a26688bd9c11b87ddfed37a3064259312338687")
            .WithPortBinding(FlociPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(FlociPort).ForPath("/_floci/health")))
            .Build();

        // The auth cookies are Secure, and the clients' cookie jar only sends Secure cookies over https.
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync(), _azurite.StartAsync(), _floci.StartAsync());

        // allowAdmin lets the reset flush the cache between tests.
        _redisConnection = await ConnectionMultiplexer.ConnectAsync($"{_redis.GetConnectionString()},allowAdmin=true");

        // No cookie jar: this client is shared by every test, so cookies from one test's login must not reach the next.
        Client = CreateClientWithoutCookieJar();

        Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                TestAuthenticationHandler.AuthenticationScheme);

        await using AsyncServiceScope scope = Services.CreateAsyncScope();

        ApplicationDbContext db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        await db.Database.MigrateAsync();

        // Kept as the migration wrote it, for the reset to put back.
        _migratedShopContent = await db.ShopContent.AsNoTracking().SingleAsync();

        _connection = new NpgsqlConnection(ConnectionString);

        await _connection.OpenAsync();

        _databaseReset = await DatabaseReset.CreateAsync(_connection);
    }

    public async Task ResetDatabaseAsync()
    {
        Emails.Clear();

        await _databaseReset.ResetAsync(_connection);

        // The reset empties every table, also the one row a migration adds, which the app expects to be there.
        await ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            db.Add(_migratedShopContent);

            await db.SaveChangesAsync();
        });

        // A cached query result from an earlier test would hide the rows this test seeds.
        foreach (IServer server in _redisConnection.GetServers())
        {
            await server.FlushAllDatabasesAsync();
        }

        // Flushing Redis does not clear the in-memory copies the app keeps in front of it.
        // "*" is HybridCache's tag for every entry.
        HybridCache cache = Services.GetRequiredService<HybridCache>();

        await cache.RemoveByTagAsync("*");
    }

    // A signed-in admin: the only role that can change products, categories and coupons.
    public HttpClient CreateAdminClient()
    {
        HttpClient client = CreateClientForUser(TestAuthenticationHandler.UserId);

        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);

        return client;
    }

    public HttpClient CreateClientForUser(Guid userId)
    {
        HttpClient client = CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                TestAuthenticationHandler.AuthenticationScheme);

        client.DefaultRequestHeaders.Add(
            TestAuthenticationHandler.UserIdHeaderName,
            userId.ToString());

        return client;
    }

    // A client that sends exactly the auth cookies given here, the way a browser would send them.
    // Use it to present a specific token, for example one that was already rotated.
    public HttpClient CreateClientWithCookies(string? accessToken = null, string? refreshToken = null)
    {
        HttpClient client = CreateClientWithoutCookieJar();

        List<string> cookies = [];

        if (accessToken is not null)
        {
            cookies.Add($"{AuthCookieNames.AccessToken}={accessToken}");
        }

        if (refreshToken is not null)
        {
            cookies.Add($"{AuthCookieNames.RefreshToken}={refreshToken}");
        }

        if (cookies.Count > 0)
        {
            client.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookies));
        }

        return client;
    }

    public HttpClient CreateClientWithoutCookieJar()
    {
        return CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = ClientOptions.BaseAddress,
            HandleCookies = false
        });
    }

    // Every test client sends the CSRF header a browser frontend sends. CsrfHeaderTests removes it.
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);

        client.DefaultRequestHeaders.Add(CsrfHeaderName, "1");
    }

    public override async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        if (_redisConnection is not null)
        {
            await _redisConnection.DisposeAsync();
        }

        await _postgres.DisposeAsync();

        await _redis.DisposeAsync();

        await _azurite.DisposeAsync();

        await _floci.DisposeAsync();

        await base.DisposeAsync();
    }

    public IServiceScope CreateScope()
    {
        return Services.CreateScope();
    }

    public async Task ExecuteScopeAsync(
        Func<IServiceProvider, Task> action)
    {
        await using AsyncServiceScope scope =
            Services.CreateAsyncScope();

        await action(scope.ServiceProvider);
    }

    public async Task<TResult> ExecuteScopeAsync<TResult>(
        Func<IServiceProvider, Task<TResult>> action)
    {
        await using AsyncServiceScope scope =
            Services.CreateAsyncScope();

        return await action(scope.ServiceProvider);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = ConnectionString,
                    ["ConnectionStrings:Redis"] = _redis.GetConnectionString(),
                    ["Storage:Provider"] = "Azure",
                    ["Storage:Azure:ConnectionString"] = _azurite.GetConnectionString(),
                    ["Storage:Azure:Container"] = "test-files",
                    // Off, so every test starts from an empty catalog. SampleCatalogSeedingTests turns it on.
                    ["SampleData:SeedCatalog"] = "false",
                    // A new random signing key for every run: no key is committed anywhere.
                    ["Jwt:SecretKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                    // The lowest accepted bcrypt cost, so the many logins in these tests stay fast.
                    ["PasswordHashing:WorkFactor"] = "10",
                    // High enough that the many auth calls in these tests are never throttled. RateLimitTests lowers it.
                    ["RateLimiting:Credentials:PermitLimit"] = "100000",
                    ["RateLimiting:Tokens:PermitLimit"] = "100000",
                    ["RateLimiting:PaymentCallbacks:PermitLimit"] = "100000"
                }));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();

            services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(ConnectionString)
                       .UseSnakeCaseNamingConvention());

            services.RemoveAll<NpgsqlDataSource>();

            services.AddSingleton(_ => NpgsqlDataSource.Create(ConnectionString));

            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(Emails);

            // It would change payments while a test looks at them. A test of the job runs a round itself (PaymentHost).
            services.Remove(services.Single(service => service.ImplementationType == typeof(UnfinishedPaymentsJob)));

            // Cache only in Redis, which ResetDatabaseAsync flushes. With the in-memory layer on, a search
            // cached by one test was still served to the next one on the CI runners, despite the reset.
            services.PostConfigure<HybridCacheOptions>(options =>
            {
                HybridCacheEntryOptions? defaults = options.DefaultEntryOptions;

                options.DefaultEntryOptions = new HybridCacheEntryOptions
                {
                    Expiration = defaults?.Expiration,
                    LocalCacheExpiration = defaults?.LocalCacheExpiration,
                    Flags = (defaults?.Flags ?? HybridCacheEntryFlags.None) | HybridCacheEntryFlags.DisableLocalCache
                };
            });

            // A request with "Authorization: Test" signs in through TestAuthenticationHandler.
            // Any other request goes through the app's real JWT bearer handler, so a test can
            // send a real token, a bad token or no token at all.
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                    TestAuthenticationHandler.AuthenticationScheme,
                    _ => { })
                .AddPolicyScheme(SelectorScheme, SelectorScheme, options =>
                    options.ForwardDefaultSelector = context =>
                        context.Request.Headers.Authorization.ToString() == TestAuthenticationHandler.AuthenticationScheme
                            ? TestAuthenticationHandler.AuthenticationScheme
                            : JwtBearerDefaults.AuthenticationScheme);

            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = SelectorScheme;
                options.DefaultAuthenticateScheme = SelectorScheme;
                options.DefaultChallengeScheme = SelectorScheme;
            });
        });
    }
}
