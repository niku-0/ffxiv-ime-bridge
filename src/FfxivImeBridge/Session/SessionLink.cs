using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

/// <summary>An Input Context the session listens to, with the handlers to detach again.</summary>
internal sealed record AttachedContext(IInputContextClient Client, Action<InputMethodInfo> OnInputMethodChanged, Action<string> OnCommitted);

/// <summary>
/// What the session has to talk to, and whether it can: the Input Context and,
/// for Degraded, why and what is under way to lift it. Each case holds only the
/// fields that are true in it — a recreation exists only after a bus loss, and
/// there is no context once the session is <see cref="Closed"/>. Closed: the
/// private constructor keeps every other type from calling it (the cases here
/// are the only ones that do), and <see cref="Match{T}"/> has one
/// function per case.
/// </summary>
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

    /// <summary>The context attached, whatever its state; null once <see cref="Closed"/>.</summary>
    public AttachedContext? Attached => Match<AttachedContext?>(h => h.Context, n => n.Context, b => b.Context, c => c.Context, _ => null);

    /// <summary>The context to talk to; null when there is nothing on the other end to talk to (<see cref="BusLost"/>, <see cref="ConnectionLost"/>) or no context attached.</summary>
    public IInputContextClient? Reachable => Match<IInputContextClient?>(h => h.Context.Client, n => n.Context.Client, _ => null, _ => null, _ => null);

    /// <summary>
    /// Forwarding with nothing behind it. A <see cref="Closed"/> session counts
    /// too: nothing is on the other end, and the Gate must not act on it.
    /// </summary>
    public bool IsDegraded => Match(_ => false, _ => true, _ => true, _ => true, _ => true);

    /// <summary>How much lifting it takes; a worse cause on top of a lesser one upgrades, never the reverse.</summary>
    public int Severity => Match(_ => 0, _ => 1, _ => 2, _ => 3, _ => 4);

    /// <summary>fcitx5 is there and answering.</summary>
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

    /// <summary>fcitx5 is there but stopped answering in time (ADR-0002); the context is kept.</summary>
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

    /// <summary>fcitx5 left the bus: its side of the context is gone, so a new one is created when it is back; <paramref name="Recreation"/> is that call, once made.</summary>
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

    /// <summary>The bus connection itself died: nothing on it can be recreated, only a Reconnect (a new session) lifts it.</summary>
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

    /// <summary>The session was disposed and let its context go.</summary>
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
