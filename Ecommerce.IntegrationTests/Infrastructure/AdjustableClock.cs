namespace Ecommerce.IntegrationTests.Infrastructure;

// The real time, moved forward by what a test says. Only the app's own reading of the time changes: timers run as usual.
internal sealed class AdjustableClock : TimeProvider
{
    private TimeSpan _offset;

    public void Advance(TimeSpan by)
    {
        _offset += by;
    }

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + _offset;
}
