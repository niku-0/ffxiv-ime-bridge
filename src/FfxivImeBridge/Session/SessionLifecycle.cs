using System.Diagnostics;

namespace FfxivImeBridge.Session;

internal sealed record OpenedSession(ForwardingSession Session, IDisposable Transport);

internal interface ISessionSource
{
    Task<OpenedSession?> OpenAsync(bool silent, bool forwarding, CancellationToken cancellationToken);
}

internal enum ReconnectTrigger
{
    Load,

    Manual,

    Automatic,
}

internal sealed class SessionLifecycle : IDisposable
{
    public static readonly TimeSpan AutomaticInterval = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    private readonly ISessionSource source;
    private readonly Configuration config;
    private readonly Action<string> chatLine;
    private readonly Action<string> log;
    private readonly TimeProvider clock;
    private readonly CancellationTokenSource disposal = new();
    private OpenedSession? opened;
    internal Task? attempt;
    private DateTimeOffset? lastAttempt;
    private bool chatBoxFocused;

    public SessionLifecycle(ISessionSource source, Configuration config, Action<string> chatLine, Action<string> log, TimeProvider clock)
    {
        this.source = source;
        this.config = config;
        this.chatLine = chatLine;
        this.log = log;
        this.clock = clock;
    }

    public ForwardingSession? Session => Volatile.Read(ref opened)?.Session;

    public bool Opening => attempt is { IsCompleted: false };

    public bool Inert => lastAttempt is not null && !Opening && Session is null;

    public void Start() => Attempt(ReconnectTrigger.Load);

    public bool Reconnect() => Attempt(ReconnectTrigger.Manual);

    public void ObserveFocus(bool chatBoxFocused)
    {
        if (this.chatBoxFocused == chatBoxFocused)
            return;
        this.chatBoxFocused = chatBoxFocused;
        if (!chatBoxFocused || !NeedsReconnect)
            return;
        if (lastAttempt is { } last && clock.GetUtcNow() - last < AutomaticInterval)
            return;
        Attempt(ReconnectTrigger.Automatic);
    }

    private bool NeedsReconnect => Inert || Session is { ConnectionLost: true };

    private bool Attempt(ReconnectTrigger trigger)
    {
        if (Opening || disposal.IsCancellationRequested)
            return false;
        lastAttempt = clock.GetUtcNow();
        var old = Interlocked.Exchange(ref opened, null);
        attempt = AttemptAsync(trigger, old);
        return true;
    }

    private async Task AttemptAsync(ReconnectTrigger trigger, OpenedSession? old)
    {
        if (old is not null)
            await TearDownAsync(old).ConfigureAwait(false);
        log($"{trigger}: climbing the transport ladder");
        OpenedSession? next = null;
        try
        {
            next = await source.OpenAsync(trigger == ReconnectTrigger.Automatic, config.InitialForwarding, disposal.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (disposal.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            log($"opening the live connection failed: {ex.Message}");
        }

        if (next is null)
        {
            log($"{trigger}: transport ladder did not pass; plugin is inert");
            if (trigger != ReconnectTrigger.Automatic)
                chatLine(Strings.NotReachable);
            return;
        }
        if (disposal.IsCancellationRequested)
        {
            await TearDownAsync(next).ConfigureAwait(false);
            return;
        }
        Volatile.Write(ref opened, next);
        log($"{trigger}: session open; forwarding {(next.Session.Forwarding ? "on" : "off")} ({config.Startup})");
        chatLine(Strings.Reachable(next.Session.Forwarding));
    }

    private async Task TearDownAsync(OpenedSession live)
    {
        try
        {
            await live.Session.DisposeAsync().AsTask().WaitAsync(Grace).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log($"tearing the session down failed: {ex.Message}");
        }
        try
        {
            live.Transport.Dispose();
        }
        catch (Exception ex)
        {
            log($"dropping the connection failed: {ex.Message}");
        }
    }

    public void Dispose() => Dispose(Grace);

    public void Dispose(TimeSpan budget)
    {
        disposal.Cancel();
        var spent = Stopwatch.StartNew();
        Wait(attempt, budget - spent.Elapsed);
        if (Interlocked.Exchange(ref opened, null) is { } live)
            Wait(TearDownAsync(live), budget - spent.Elapsed);
        disposal.Dispose();
    }

    private void Wait(Task? task, TimeSpan remaining)
    {
        if (task is null)
            return;
        try
        {
            if (remaining <= TimeSpan.Zero || !task.Wait(remaining))
                log("unload budget spent; fcitx5 reaps the context when the connection drops");
        }
        catch (AggregateException ex)
        {
            log($"cleanup failed on unload: {ex.InnerException?.Message}");
        }
    }
}
