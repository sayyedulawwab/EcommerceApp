using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ecommerce.IntegrationTests.Infrastructure;

// Runs other work at chosen moments of one request, so that it loses a race the same way every time.
// Each hook runs once.
internal sealed class RacingSaves : SaveChangesInterceptor
{
    public Func<Task>? BeforeSave { get; set; }

    // Runs as the save fails, while its transaction is still open.
    public Action? OnFailedSave { get; set; }

    // Why the save failed.
    public Exception? Failure { get; private set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Func<Task>? work = BeforeSave;
        BeforeSave = null;

        if (work is not null)
        {
            await work();
        }

        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Record(eventData.Exception);

        return Task.CompletedTask;
    }

    // EF Core reports a changed concurrency token here, not as a failed save.
    public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        Record(eventData.Exception);

        return ValueTask.FromResult(result);
    }

    private void Record(Exception exception)
    {
        Failure ??= exception;

        Action? work = OnFailedSave;
        OnFailedSave = null;
        work?.Invoke();
    }
}

internal sealed class RacingReads : DbCommandInterceptor
{
    // The table whose next read is raced.
    public string Table { get; set; } = "products";

    public Func<Task>? BeforeRead { get; set; }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (BeforeRead is { } work && command.CommandText.Contains($"FROM {Table}", StringComparison.Ordinal))
        {
            BeforeRead = null;
            await work();
        }

        return result;
    }
}
