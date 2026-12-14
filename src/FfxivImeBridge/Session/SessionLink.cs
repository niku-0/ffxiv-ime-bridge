using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

internal sealed record AttachedContext(IInputContextClient Client, Action<InputMethodInfo> OnInputMethodChanged, Action<string> OnCommitted);

internal abstract record SessionLink
{
    private SessionLink() { }

    public abstract T Match<T>(
        Func<Healthy, T> healthy,
        Func<NotAnswering, T> notAnswering,
        Func<BusLost, T> busLost,
        Func<ConnectionLost, T> connectionLost,
        Func<Closed, T> closed
    );

    public AttachedContext? Attached => Match<AttachedContext?>(h => h.Context, n => n.Context, b => b.Context, c => c.Context, _ => null);

    public IInputContextClient? Reachable => Match<IInputContextClient?>(h => h.Context.Client, n => n.Context.Client, _ => null, _ => null, _ => null);

    public bool IsDegraded => Match(_ => false, _ => true, _ => true, _ => true, _ => true);

    public int Severity => Match(_ => 0, _ => 1, _ => 2, _ => 3, _ => 4);

    public sealed record Healthy(AttachedContext Context) : SessionLink
    {
        public override T Match<T>(
            Func<Healthy, T> healthy,
            Func<NotAnswering, T> notAnswering,
            Func<BusLost, T> busLost,
            Func<ConnectionLost, T> connectionLost,
            Func<Closed, T> closed
        ) => healthy(this);
    }

    public sealed record NotAnswering(AttachedContext Context) : SessionLink
    {
        public override T Match<T>(
            Func<Healthy, T> healthy,
            Func<NotAnswering, T> notAnswering,
            Func<BusLost, T> busLost,
            Func<ConnectionLost, T> connectionLost,
            Func<Closed, T> closed
        ) => notAnswering(this);
    }

    public sealed record BusLost(AttachedContext Context, Task<IInputContextClient>? Recreation) : SessionLink
    {
        public override T Match<T>(
            Func<Healthy, T> healthy,
            Func<NotAnswering, T> notAnswering,
            Func<BusLost, T> busLost,
            Func<ConnectionLost, T> connectionLost,
            Func<Closed, T> closed
        ) => busLost(this);
    }

    public sealed record ConnectionLost(AttachedContext Context) : SessionLink
    {
        public override T Match<T>(
            Func<Healthy, T> healthy,
            Func<NotAnswering, T> notAnswering,
            Func<BusLost, T> busLost,
            Func<ConnectionLost, T> connectionLost,
            Func<Closed, T> closed
        ) => connectionLost(this);
    }

    public sealed record Closed : SessionLink
    {
        public override T Match<T>(
            Func<Healthy, T> healthy,
            Func<NotAnswering, T> notAnswering,
            Func<BusLost, T> busLost,
            Func<ConnectionLost, T> connectionLost,
            Func<Closed, T> closed
        ) => closed(this);
    }
}
