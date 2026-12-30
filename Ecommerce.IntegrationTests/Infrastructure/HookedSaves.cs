using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ecommerce.IntegrationTests.Infrastructure;

// Sends another request once, just before the first save: after the held request has read its data and before
// it writes it.
internal sealed class HookedSaves : SaveChangesInterceptor
{
    public Func<Task<HttpResponseMessage>>? BeforeSave { get; set; }

    // The answer to that request.
    public HttpResponseMessage? Response { get; private set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Func<Task<HttpResponseMessage>>? request = BeforeSave;
        BeforeSave = null;

        if (request is not null)
        {
            Response = await request();
        }

        return result;
    }
}
