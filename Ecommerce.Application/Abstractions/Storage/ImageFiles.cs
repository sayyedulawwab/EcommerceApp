using System.Runtime.ExceptionServices;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Abstractions.Storage;

// What every kind of picture does with its file: store it with its row, open it, and remove it.
internal static class ImageFiles
{
    // Stores an upload's file, before its row: a row never points at a file that was not stored. A storage call that
    // fails or throws may still have stored the file, so it is deleted.
    public static async Task<Result> StoreAsync(IFileStorage fileStorage, ILogger logger, string key, Stream content, ImageType type, CancellationToken cancellationToken)
    {
        bool stored = false;

        try
        {
            Result file = await fileStorage.SaveAsync(key, content, type.ContentType, cancellationToken);

            stored = file.IsSuccess;

            return file;
        }
        finally
        {
            if (!stored)
            {
                await DeleteAsync(fileStorage, logger, key);
            }
        }
    }

    // Saves the row of a stored file. Null when the row is saved. Otherwise why it isn't, and whether it is certainly
    // not there: then the file is deleted. A UniqueConstraintException is the caller's to handle.
    // save and rowExists take no cancellation token: with the file stored, a client that leaves must not make a
    // committed row lose its file.
    public static async Task<RowFailure?> TrySaveRowAsync(IFileStorage fileStorage, ILogger logger, string key, Func<Task> save, Func<Task<bool>> rowExists)
    {
        try
        {
            await save();

            return null;
        }
        catch (Exception exception) when (exception is not UniqueConstraintException)
        {
            // PostgreSQL may have committed the row although its answer was lost.
            bool? exists = await CheckAsync(logger, key, rowExists);

            if (exists == true)
            {
                logger.LogWarning(exception, "Saving the picture {StorageKey} failed, but its row was saved", key);

                return null;
            }

            if (exists == false)
            {
                await DeleteAsync(fileStorage, logger, key);
            }

            return new RowFailure(ExceptionDispatchInfo.Capture(exception), RowIsMissing: exists == false);
        }
    }

    // Opens the file of a picture that has a row. notFound is the picture's own error, for a file that is gone.
    public static async Task<Result<StoredFile>> OpenAsync(IFileStorage fileStorage, ILogger logger, string key, ImageType type, Error notFound, CancellationToken cancellationToken)
    {
        Result<StoredFile> file = await fileStorage.OpenReadAsync(key, cancellationToken);

        if (file.IsFailure)
        {
            if (file.Error != FileStorageErrors.NotFound)
            {
                return file;
            }

            logger.LogWarning("The file {StorageKey} of a picture is missing from storage", key);

            return Result.Failure<StoredFile>(notFound);
        }

        // The type read from the file's bytes at upload, not whatever storage holds.
        return file.Value with { ContentType = type.ContentType };
    }

    // Removes the file of a picture that has no row, or is about to have none.
    // Takes no cancellation token: the row is already gone, so a client that gives up must not leave the file behind.
    // A file that can't be deleted is logged with its key, for removal by hand, and the request is not failed.
    public static async Task DeleteAsync(IFileStorage fileStorage, ILogger logger, string key)
    {
        try
        {
            Result result = await fileStorage.DeleteAsync(key, CancellationToken.None);

            if (result.IsFailure)
            {
                logger.LogWarning("Could not delete the file {StorageKey}: {ErrorCode}. It may still be in storage", key, result.Error.Name);
            }
        }
#pragma warning disable CA1031 // Whatever went wrong, the request has already done its work.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Could not delete the file {StorageKey}. It may still be in storage", key);
        }
    }

    // Null when the database can't say. The file then stays: a row may point at it.
    private static async Task<bool?> CheckAsync(ILogger logger, string key, Func<Task<bool>> rowExists)
    {
        try
        {
            return await rowExists();
        }
#pragma warning disable CA1031 // Whatever went wrong, the save's own exception is the one to report.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Could not check whether a picture was saved. Its file {StorageKey} stays in storage", key);

            return null;
        }
    }

    internal sealed record RowFailure(ExceptionDispatchInfo Cause, bool RowIsMissing);
}
