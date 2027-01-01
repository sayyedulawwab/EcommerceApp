using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ecommerce.IntegrationTests.Infrastructure;

// Counts the queries EF Core sends, so a test can tell that a page doesn't take one for each row.
internal sealed class CountingReads : DbCommandInterceptor
{
    private int _count;

    public int Count => _count;

    public void Reset()
    {
        Interlocked.Exchange(ref _count, 0);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);

        return ValueTask.FromResult(result);
    }
}
