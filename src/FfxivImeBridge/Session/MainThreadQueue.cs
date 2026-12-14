using System.Collections.Concurrent;

namespace FfxivImeBridge.Session;

internal sealed class MainThreadQueue
{
    private readonly ConcurrentQueue<Action> pending = new();

    public void Post(Action action) => pending.Enqueue(action);

    public void Drain()
    {
        while (pending.TryDequeue(out var action))
            action();
    }
}
