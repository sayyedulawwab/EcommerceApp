using System.Collections.Concurrent;
using System.Diagnostics;

namespace Ecommerce.IntegrationTests.Payments;

// Records everything a trace exporter could take from the app's activities, the HTTP client's included.
// Server activities are left out: the fake gateway runs in this process, and what it receives isn't the app's trace.
internal sealed class ActivityRecorder : IDisposable
{
    private readonly ActivityListener _listener;

    public ConcurrentQueue<string> Values { get; } = new();

    public ActivityRecorder()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = Record,
        };

        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
    }

    private void Record(Activity activity)
    {
        if (activity.Kind == ActivityKind.Server)
        {
            return;
        }

        IEnumerable<KeyValuePair<string, object?>> tags = activity.TagObjects.Concat(activity.Events.SelectMany(e => e.Tags));

        Values.Enqueue(
            $"{activity.OperationName} {activity.DisplayName} {activity.StatusDescription} "
            + string.Join(" ", tags.Select(tag => $"{tag.Key}={tag.Value}")));
    }
}
