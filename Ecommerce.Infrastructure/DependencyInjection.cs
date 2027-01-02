using Amazon.S3;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Emails;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Payments;
using Ecommerce.Application.Products;
using Ecommerce.Application.Shop;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Infrastructure.Auth;
using Ecommerce.Infrastructure.Data;
using Ecommerce.Infrastructure.DomainEvents;
using Ecommerce.Infrastructure.Emails;
using Ecommerce.Infrastructure.Health;
using Ecommerce.Infrastructure.Payments;
using Ecommerce.Infrastructure.Repositories;
using Ecommerce.Infrastructure.Shop;
using Ecommerce.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;
using StackExchange.Redis;

namespace Ecommerce.Infrastructure;
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // .NET's own clock abstraction. Handlers take TimeProvider, so a test can pass a fixed clock instead.
        services.AddSingleton(TimeProvider.System);
        services.AddTransient<IEmailService, EmailService>();
        services.AddTransient<IDomainEventsDispatcher, DomainEventsDispatcher>();

        services.AddStackExchangeRedisCache(redisOptions =>
        {
            string? connection = configuration.GetConnectionString("Redis");

            // ConfigurationOptions.Parse throws on an empty string, so without a connection string the options stay unset.
            if (string.IsNullOrWhiteSpace(connection))
            {
                return;
            }

            // Fail fast while Redis is down: a command fails at once instead of waiting in the client's
            // backlog until its 5 s timeout, so HybridCache falls back to the database without slowing
            // the request. The cost: commands sent during a short reconnect fail too, and go to the database.
            var redis = ConfigurationOptions.Parse(connection);
            redis.BacklogPolicy = BacklogPolicy.FailFast;
            redisOptions.ConfigurationOptions = redis;
        });

        // HybridCache keeps results in memory (L1) and in Redis (L2, the IDistributedCache above).
        // These lifetimes are starting values, not measured ones.
        services.AddHybridCache(hybridOptions => hybridOptions.DefaultEntryOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromMinutes(5),
            LocalCacheExpiration = TimeSpan.FromMinutes(1)
        });

        AddPersistence(services, configuration);
        AddAuthentication(services);
        AddFileStorage(services);
        // After the file storage: hosted services start in this order, and the seeder needs the container.
        AddSampleData(services);
        AddShop(services);
        AddPayments(services);

        // Status only: the endpoint is anonymous, so it never reports details or exceptions.
        // Without Redis the API still answers correctly, from the database (the Redis client fails fast, above):
        // HybridCache logs failed Redis reads and writes and runs the query, and ProductCache
        // logs a failed clear. So a Redis failure is Degraded (still 200, the container keeps its traffic), not
        // Unhealthy (503, Traefik drops every container at once).
        // File storage has no check: only the calls that need it fail while it is down.
        // The timeout keeps a Redis that never answers inside the compose probe's 5 s limit.
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database")
            .AddCheck<RedisHealthCheck>("redis", failureStatus: HealthStatus.Degraded, timeout: TimeSpan.FromSeconds(2));

        return services;
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        // Read when first resolved, not at registration: building the migration bundle starts the app
        // without any environment config and never touches the database.
        string GetConnectionString() => configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Database' is not configured.");

        services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(GetConnectionString()).UseSnakeCaseNamingConvention());

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddScoped<IProductQueryRepository, ProductQueryRepository>();

        // One data source for the app's lifetime: it owns the connection pool, and Dapper queries
        // open their connections from it. Created on first use, for the same reason as above.
        services.AddSingleton(_ => NpgsqlDataSource.Create(GetConnectionString()));
    }

    private static void AddSampleData(IServiceCollection services)
    {
        services.ConfigureOptions<SampleDataOptionsSetup>();
        services.AddHostedService<SampleCatalogSeeder>();
    }

    private static void AddAuthentication(IServiceCollection services)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.ConfigureOptions<JwtOptionsSetup>();

        // Fail at startup, not on the first login, when the key is missing or too short.
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddOptions<JwtOptions>().ValidateOnStart();

        services.ConfigureOptions<JwtBearerOptionsSetup>();

        services.AddSingleton<IJwtService, JwtService>();
        services.AddOptions<PasswordHashingOptions>()
            .BindConfiguration("PasswordHashing")
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IAuthService, AuthService>();
    }

    private static void AddShop(IServiceCollection services)
    {
        services.ConfigureOptions<ShopOptionsSetup>();

        // Fail at startup, not on the first request, when a market has no usable delivery fee.
        services.AddSingleton<IValidateOptions<ShopOptions>, ShopOptionsValidator>();
        services.AddOptions<ShopOptions>().ValidateOnStart();
    }

    private static void AddPayments(IServiceCollection services)
    {
        services.ConfigureOptions<OnlinePaymentOptionsSetup>();
        services.AddSingleton<IValidateOptions<OnlinePaymentOptions>, OnlinePaymentOptionsValidator>();
        services.AddOptions<OnlinePaymentOptions>().ValidateOnStart();

        services.ConfigureOptions<SslCommerzOptionsSetup>();

        // Fail at startup when a store is set together with anything but the sandbox.
        services.AddSingleton<IValidateOptions<SslCommerzOptions>, SslCommerzOptionsValidator>();
        services.AddOptions<SslCommerzOptions>().ValidateOnStart();

        services.AddHttpClient<IPaymentGateway, SslCommerzPaymentGateway>(client =>
            {
                // A customer is waiting for the payment page.
                client.Timeout = TimeSpan.FromSeconds(10);
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            // No redirects: one would send the request, store password included, somewhere else.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            // The factory's own logs name the address, and asking about a payment puts the password in it.
            .RemoveAllLoggers();

        services.AddHostedService<UnfinishedPaymentsJob>();
    }

    private static void AddFileStorage(IServiceCollection services)
    {
        services.ConfigureOptions<StorageOptionsSetup>();

        // Checked when the app starts, so building the migration bundle, which only builds the host, is not stopped.
        services.AddSingleton<IValidateOptions<StorageOptions>, StorageOptionsValidator>();
        services.AddOptions<StorageOptions>().ValidateOnStart();

        // The provider is chosen on first use, not here: configuration is not complete yet at registration.
        services.AddSingleton<IFileStorage>(sp =>
            sp.GetRequiredService<IOptions<StorageOptions>>().Value.Provider switch
            {
                StorageOptions.AzureProvider => ActivatorUtilities.CreateInstance<AzureBlobFileStorage>(sp),
                StorageOptions.S3Provider => ActivatorUtilities.CreateInstance<S3FileStorage>(sp),
                _ => new UnavailableFileStorage()
            });

        services.AddSingleton(sp => AzureBlobFileStorage.CreateContainerClient(sp.GetRequiredService<IOptions<StorageOptions>>().Value.Azure));
        services.AddSingleton<IAmazonS3>(sp => S3FileStorage.CreateClient(sp.GetRequiredService<IOptions<StorageOptions>>().Value.S3));

        services.AddHostedService<StorageStartup>();
    }
}
