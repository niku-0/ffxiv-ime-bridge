using System.Collections.Concurrent;
using System.Diagnostics;
using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

internal enum DegradedCause
{
    Timeouts,

    BusLost,

    ConnectionLost,
}

internal abstract record KeyAnswer
{
    private KeyAnswer() { }

    public abstract T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked);

    public sealed record Consumed(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            consumed(this);
    }

    public sealed record Declined(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            declined(this);
    }

    public sealed record TimedOut(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            timedOut(this);
    }

    public sealed record NotAsked : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            notAsked(this);
    }
}

internal sealed class ForwardingSession : IAsyncDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(50);

    public const int TimeoutsBeforeDegraded = 3;

    private readonly IInputContextFactory factory;
    private readonly Action<string> chatLine;
    private readonly Action<string> log;
    private readonly MainThreadQueue queue = new();
    private readonly ConcurrentQueue<UserText> commits = new();
    private readonly CancellationTokenSource disposal = new();
    private readonly TimeSpan askTimeout;
    private SessionLink link;
    private bool fcitxOnBus = true;
    private bool forwarding;
    private bool chatBoxFocused;
    private int consecutiveTimeouts;
    private int trayIconReads;

    private ForwardingSession(IInputContextFactory factory, IInputContextClient context, Action<string> chatLine, Action<string> log, TimeSpan askTimeout)
    {
        this.factory = factory;
        this.chatLine = chatLine;
        this.log = log;
        this.askTimeout = askTimeout;
        factory.AvailabilityChanged += available => queue.Post(() => OnAvailabilityChanged(available));
        factory.ConnectionLost += reason => queue.Post(() => OnConnectionLost(reason));
        factory.TrayIconChanged += () => queue.Post(ReadTrayIcon);
        link = new SessionLink.Healthy(Attach(context));
    }

    public static async Task<ForwardingSession> OpenAsync(
        IInputContextFactory factory,
        Action<string> chatLine,
        Action<string> log,
        bool forwarding = false,
        CancellationToken cancellationToken = default,
        TimeSpan? askTimeout = null
    )
    {
        var context = await factory.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        return new ForwardingSession(factory, context, chatLine, log, askTimeout ?? DefaultTimeout) { forwarding = forwarding };
    }

    public bool Forwarding
    {
        get => forwarding;
        set
        {
            if (forwarding == value)
                return;
            forwarding = value;
            chatLine(Strings.ForwardingFlipped(value));
        }
    }

    public bool Degraded => link.IsDegraded;

    public bool ConnectionLost => link.Match(healthy: _ => false, notAnswering: _ => false, busLost: _ => false, connectionLost: _ => true, closed: _ => false);

    private bool NothingToTell => link.Match(_ => false, _ => false, _ => true, _ => true, _ => false);

    public bool GateActive => Forwarding && !Degraded;

    public InputMethodInfo? CurrentInputMethod { get; private set; }

    /// <summary>
    /// Another program taking fcitx5's focus while the Chat Box keeps the game's lends it that program's icon until the next key, which fcitx5 focuses this context again for.
    /// </summary>
    public string? TrayIcon { get; private set; }

    public CompositionState Composition { get; private set; } = CompositionState.Idle;

    public bool IsComposing => link.Attached?.Client.State.IsComposing ?? false;

    public void TakeSnapshot() => Composition = link.Attached?.Client.State ?? CompositionState.Idle;

    public bool ChatBoxFocused => chatBoxFocused;

    public IndicatorGlyph? IndicatorGlyph =>
        Degraded ? Session.IndicatorGlyph.Degraded
        : CurrentInputMethod is { } im ? Session.IndicatorGlyph.For(im, TrayIcon)
        : null;

    public bool TryTakeCommit(out UserText text) => commits.TryDequeue(out text);

    public KeyAnswer Ask(KeyEvent key)
    {
        if (link.Reachable is not { } reachable)
            return new KeyAnswer.NotAsked();
        var call = reachable.ProcessKeyAsync(key);
        var started = Stopwatch.GetTimestamp();
        bool answered;
        try
        {
            answered = call.Wait(askTimeout);
        }
        catch (AggregateException)
        {
            answered = false;
        }
        var waited = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        if (!answered)
        {
            if (++consecutiveTimeouts >= TimeoutsBeforeDegraded)
            {
                consecutiveTimeouts = 0;
                MarkDegraded(DegradedCause.Timeouts);
            }
            return new KeyAnswer.TimedOut(waited);
        }
        consecutiveTimeouts = 0;
        return call.Result ? new KeyAnswer.Consumed(waited) : new KeyAnswer.Declined(waited);
    }

    public void Tell(KeyEvent key) => link.Reachable?.SendKey(key);

    public void SelectCandidate(int index) => link.Reachable?.SelectCandidate(index);

    public void NextPage() => link.Reachable?.NextPage();

    public void PreviousPage() => link.Reachable?.PreviousPage();

    private void MarkDegraded(DegradedCause cause)
    {
        if (link.Attached is not { } attached)
            return;
        var next = cause switch
        {
            DegradedCause.Timeouts => new SessionLink.NotAnswering(attached),
            DegradedCause.BusLost => new SessionLink.BusLost(attached, null),
            DegradedCause.ConnectionLost => (SessionLink)new SessionLink.ConnectionLost(attached),
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, null),
        };
        if (link.Severity >= next.Severity)
            return;
        var entering = !link.IsDegraded;
        link = next;
        log($"forwarding degraded: {cause}");
        if (entering)
        {
            chatLine(
                cause switch
                {
                    DegradedCause.BusLost => Strings.DegradedBusLost,
                    DegradedCause.ConnectionLost => Strings.DegradedConnectionLost,
                    DegradedCause.Timeouts => Strings.DegradedNotAnswering,
                    _ => Strings.DegradedNotAnswering,
                }
            );
        }
    }

    public void ObserveFocus(bool chatBoxFocused)
    {
        if (this.chatBoxFocused == chatBoxFocused)
            return;
        this.chatBoxFocused = chatBoxFocused;
        if (chatBoxFocused)
            OnFocusGained();
        else
            OnFocusLost();
    }

    private void OnFocusGained()
    {
        var focusIn = link.Match(
            healthy: _ => true,
            notAnswering: notAnswering =>
            {
                link = new SessionLink.Healthy(notAnswering.Context);
                log("forwarding degraded lifted on focus gain");
                return true;
            },
            busLost: busLost =>
            {
                if (!fcitxOnBus || busLost.Recreation is not null)
                    return false;
                log("fcitx5 is back; recreating the input context");
                link = busLost with { Recreation = factory.CreateContextAsync(disposal.Token) };
                return false;
            },
            connectionLost: _ => false,
            closed: _ => false
        );
        if (focusIn)
            FocusIn();
    }

    private void FocusIn()
    {
        link.Attached?.Client.FocusIn();
        ReadTrayIcon();
    }

    private void ReadTrayIcon()
    {
        if (!chatBoxFocused || NothingToTell)
            return;
        var read = ++trayIconReads;
        factory
            .GetTrayIconNameAsync(disposal.Token)
            .ContinueWith(
                t =>
                    queue.Post(() =>
                    {
                        if (read == trayIconReads && chatBoxFocused)
                            TrayIcon = t.Result;
                    }),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
    }

    private void OnFocusLost()
    {
        if (link.Reachable is not { } reachable)
            return;
        reachable.Reset();
        reachable.FocusOut();
    }

    private void OnAvailabilityChanged(bool available)
    {
        fcitxOnBus = available;
        log($"fcitx5 {(available ? "appeared on" : "left")} the bus");
        if (!available)
            MarkDegraded(DegradedCause.BusLost);
    }

    private void OnConnectionLost(string reason)
    {
        log($"connection lost: {reason}");
        MarkDegraded(DegradedCause.ConnectionLost);
    }

    public void Tick()
    {
        queue.Drain();
        link.Match(
            healthy: _ => Unit.Value,
            notAnswering: _ => Unit.Value,
            busLost: busLost =>
            {
                if (busLost.Recreation is { IsCompleted: true } done)
                    CompleteRecreation(busLost, done);
                return Unit.Value;
            },
            connectionLost: _ => Unit.Value,
            closed: _ => Unit.Value
        );
        TakeSnapshot();
    }

    private void CompleteRecreation(SessionLink.BusLost busLost, Task<IInputContextClient> done)
    {
        if (!done.IsCompletedSuccessfully)
        {
            log($"recreating the input context failed: {done.Exception?.InnerException?.Message ?? "cancelled"}");
            link = busLost with { Recreation = null };
            return;
        }
        Detach(busLost.Context);
        link = new SessionLink.Healthy(Attach(done.Result));
        log("input context recreated; forwarding degraded lifted");
        Forget(busLost.Context.Client.DisposeAsync());
        if (chatBoxFocused)
            FocusIn();
    }

    private AttachedContext Attach(IInputContextClient next)
    {
        CurrentInputMethod = null;
        TrayIcon = null;
        var attached = new AttachedContext(next, info => queue.Post(() => CurrentInputMethod = info), text => commits.Enqueue(new UserText(text)));
        next.InputMethodChanged += attached.OnInputMethodChanged;
        next.Committed += attached.OnCommitted;
        return attached;
    }

    private static void Detach(AttachedContext attached)
    {
        attached.Client.InputMethodChanged -= attached.OnInputMethodChanged;
        attached.Client.Committed -= attached.OnCommitted;
    }

    private void Forget(ValueTask task)
    {
        if (task.IsCompletedSuccessfully)
            return;
        task.AsTask().OnFault(ex => log($"disposing the old input context failed: {ex.Message}"));
    }

    public async ValueTask DisposeAsync()
    {
        disposal.Cancel();
        if (chatBoxFocused)
            ObserveFocus(chatBoxFocused: false);
        if (link.Attached is not { } old)
            return;
        var nothingToTell = NothingToTell;
        Detach(old);
        link = new SessionLink.Closed();
        if (nothingToTell)
            old.Client.Abandon();
        else
            await old.Client.DisposeAsync().ConfigureAwait(false);
    }
}
