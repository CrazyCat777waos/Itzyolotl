using Itzyolotl.Application.Abstractions;

namespace Itzyolotl.Integration.Tests.Support;

public sealed class RecordingNotifier : IOrderNotifier
{
    private int calls;

    public int Calls => Volatile.Read(ref calls);

    public Task NotifyQueueChangedAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref calls);
        return Task.CompletedTask;
    }
}