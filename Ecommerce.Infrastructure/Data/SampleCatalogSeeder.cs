using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Data;

// Runs once when the app starts, before it listens: with SampleData:SeedCatalog on, an empty products table
// gets the sample catalog. Everything is saved in one transaction, so a failure leaves no rows and the next
// start tries again. A bad catalog file is a mistake in the build, and stops the start.
internal sealed class SampleCatalogSeeder(
    IOptions<SampleDataOptions> options,
    IServiceScopeFactory scopeFactory,
    IFileStorage fileStorage,
    HybridCache cache,
    TimeProvider timeProvider,
    ILogger<SampleCatalogSeeder> logger) : IHostedService
{
    // The PostgreSQL advisory lock that lets one instance seed. Any number that nothing else locks.
    private const long LockKey = 7_201_468_113;

    // For all pictures together, so slow storage doesn't hold up the start.
    private static readonly TimeSpan PictureTimeLimit = TimeSpan.FromSeconds(20);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.SeedCatalog)
        {
            return;
        }

        try
        {
            await SeedAsync(cancellationToken);
        }
#pragma warning disable CA1031 // Sample data must not keep the API from starting.
        catch (Exception exception) when (exception is not InvalidDataException && !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogError(exception, "Could not seed the sample catalog. Restart the app to try again");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        ApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Two instances can start at once (a blue-green deploy) and both see an empty table. The one that
        // doesn't get the lock skips instead of waiting. The lock ends with the transaction.
        List<bool> locked = await dbContext.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"")
            .ToListAsync(cancellationToken);

        if (!locked[0])
        {
            logger.LogInformation("Another instance is seeding the sample catalog");

            return;
        }

        if (await dbContext.Products.AnyAsync(cancellationToken))
        {
            return;
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        List<Category> existingCategories = await dbContext.Categories.ToListAsync(cancellationToken);
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, existingCategories, now);

        dbContext.Categories.AddRange(catalog.NewCategories);
        dbContext.Products.AddRange(catalog.Products.Select(sample => sample.Product));

        await AddPicturesAsync(dbContext, catalog, now, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Another instance on the same Redis may have cached the empty shop.
        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        logger.LogInformation("Seeded {Count} sample products", catalog.Products.Count);
    }

    // Stops at the first picture the storage doesn't take: the products are still seeded, the rest without one.
    // The opening picture comes after the products' pictures, and only when all of them were taken.
    private async Task AddPicturesAsync(
        ApplicationDbContext dbContext,
        SampleCatalog catalog,
        DateTime now,
        CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(PictureTimeLimit);

        IReadOnlyList<SampleProduct> samples = catalog.Products;

        for (int saved = 0; saved < samples.Count; saved++)
        {
            SampleProduct sample = samples[saved];

            if (!await TrySaveAsync(sample.Picture.StorageKey, sample.PicturePath, sample.Picture.ContentType, limit.Token, cancellationToken))
            {
                logger.LogWarning(
                    "File storage is unavailable or too slow: {Saved} of {Total} sample products got their picture",
                    saved,
                    samples.Count);

                return;
            }

            dbContext.ProductImages.Add(sample.Picture);
        }

        if (catalog.OpeningPicture is not null)
        {
            await AddOpeningPictureAsync(dbContext, catalog.OpeningPicture, now, limit.Token, cancellationToken);
        }
    }

    // A picture the shop already has stays. The content keeps its texts.
    private async Task AddOpeningPictureAsync(
        ApplicationDbContext dbContext,
        SampleOpeningPicture sample,
        DateTime now,
        CancellationToken limit,
        CancellationToken cancellationToken)
    {
        ShopContent content = await dbContext.ShopContent.SingleAsync(cancellationToken);

        if (content.OpeningImageId is not null)
        {
            return;
        }

        bool saved = await TrySaveAsync(sample.Image.StorageKey, sample.PicturePath, sample.Image.ContentType, limit, cancellationToken)
            && (sample.PhoneImage is null
                || await TrySaveAsync(sample.PhoneImage.StorageKey, sample.PhonePicturePath!, sample.PhoneImage.ContentType, limit, cancellationToken));

        if (!saved)
        {
            logger.LogWarning("File storage is unavailable or too slow: the shop got no opening picture");

            return;
        }

        dbContext.ShopImages.Add(sample.Image);

        if (sample.PhoneImage is not null)
        {
            dbContext.ShopImages.Add(sample.PhoneImage);
        }

        Result updated = ShopContent.Update(
            content,
            content.Name,
            content.Headline,
            content.FooterText,
            content.AboutPage,
            content.DeliveryPage,
            content.ReturnsPage,
            sample.Picture,
            content.Version,
            now);

        if (updated.IsFailure)
        {
            throw new InvalidOperationException(updated.Error.Description);
        }
    }

    private async Task<bool> TrySaveAsync(string storageKey, string path, ImageType type, CancellationToken limit, CancellationToken cancellationToken)
    {
        await using FileStream file = File.OpenRead(path);

        try
        {
            Result result = await fileStorage.SaveAsync(storageKey, file, type.ContentType, limit);

            return result.IsSuccess;
        }
        // The time limit above, not the app stopping. When an earlier try of the storage client had already thrown,
        // the client wraps the cancellation in an AggregateException.
        catch (Exception exception) when (exception is OperationCanceledException or AggregateException
            && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
