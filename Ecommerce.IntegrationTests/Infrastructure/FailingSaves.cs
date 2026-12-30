using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ecommerce.IntegrationTests.Infrastructure;

// Makes saves fail: before they reach the database, or after it committed them, as when its answer is lost.
internal sealed class FailingSaves : ISaveChangesInterceptor, IDbCommandInterceptor
{
    private bool _down;

    public bool Fails { get; set; }

    public bool Commits { get; init; }

    // Whether every query after the failed save fails too.
    public bool StaysDown { get; init; }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (Fails && !Commits)
        {
            Fail();
        }

        return ValueTask.FromResult(result);
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (Fails && Commits)
        {
            Fail();
        }

        return ValueTask.FromResult(result);
    }

    public ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        return _down
            ? throw new TimeoutException("The database is away.")
            : ValueTask.FromResult(result);
    }

    private void Fail()
    {
        _down = StaysDown;

        throw new TimeoutException("The database's answer was lost.");
    }
}
