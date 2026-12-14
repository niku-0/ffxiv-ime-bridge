using System.Collections.Concurrent;
using System.Diagnostics;
using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

/// <summary>Why Forwarding became Degraded: the argument of <c>MarkDegraded</c>, which moves the session to the matching <see cref="SessionLink"/> case; that case holds what lifts it.</summary>
internal enum DegradedCause
{
    /// <summary>fcitx5 is there but stopped answering in time (ADR-0002); the context is kept.</summary>
    Timeouts,

    /// <summary>fcitx5 left the bus: its side of the Input Context is gone, so a new one is created when it is back.</summary>
    BusLost,

    /// <summary>The bus connection itself died: nothing on it can be recreated, only a Reconnect (a new session) lifts it.</summary>
    ConnectionLost,
}

/// <summary>
/// The answer to <see cref="ForwardingSession.Ask"/>: what became of a key
/// fcitx5 was asked about, with how long the wait took — or <see cref="NotAsked"/>,
/// which has no wait. Closed: <see cref="Match{T}"/> has one function per case.
/// </summary>
internal abstract record KeyAnswer
{
    private KeyAnswer() { }

    public abstract T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked);

    /// <summary>fcitx5 took the key.</summary>
    public sealed record Consumed(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            consumed(this);
    }

    /// <summary>fcitx5 let the key go.</summary>
    public sealed record Declined(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            declined(this);
    }

    /// <summary>No answer within the ask timeout, or the call faulted (ADR-0002).</summary>
    public sealed record TimedOut(double WaitMs) : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            timedOut(this);
    }

    /// <summary>There was nothing to ask: no call was made and nothing waited for.</summary>
    public sealed record NotAsked : KeyAnswer
    {
        public override T Match<T>(Func<Consumed, T> consumed, Func<Declined, T> declined, Func<TimedOut, T> timedOut, Func<NotAsked, T> notAsked) =>
            notAsked(this);
    }
}

/// <summary>
/// The plugin's one Input Context, tied to the Chat Box's focus, and the
/// Forwarding/Degraded state around it. Main thread only, except the library
/// events that <see cref="MainThreadQueue"/> carries over. The Gate acts iff
/// <see cref="GateActive"/>. A dead connection (<see cref="ConnectionLost"/>)
/// is the end of the session's usefulness: the owner replaces it by a Reconnect.
/// </summary>
internal sealed class ForwardingSession : IAsyncDisposable
{
    /// <summary>ADR-0002: measured ~10 ms from inside Wine; a key past this is swallowed.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(50);

    /// <summary>This many timeouts in a row, with no answer between, mean fcitx5 is not answering: Forwarding goes Degraded.</summary>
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

    /// <summary>Creates the first Input Context and the session around it.</summary>
    /// <param name="chatLine">Prints a local chat line (never a sent message).</param>
    /// <param name="forwarding">What Forwarding starts as (the config's startup behaviour); not a flip, so no chat line.</param>
    /// <param name="askTimeout">How long <see cref="Ask"/> waits; null is <see cref="DefaultTimeout"/>.</param>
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

    /// <summary>The user's choice: keys typed into the focused Chat Box go to fcitx5. Every flip prints a chat line.</summary>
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

    /// <summary>Forwarding with nothing behind it: fcitx5 gone or not answering. Lifts on the next Chat Box focus gain, except <see cref="ConnectionLost"/> and a closed session, which never lift.</summary>
    public bool Degraded => link.IsDegraded;

    /// <summary>Degraded because the connection died: only a Reconnect lifts it.</summary>
    public bool ConnectionLost => link.Match(healthy: _ => false, notAnswering: _ => false, busLost: _ => false, connectionLost: _ => true, closed: _ => false);

    /// <summary>
    /// There is nothing on the other end to talk to: fcitx5 left the bus (it
    /// reaped its side of the context) or the connection died. Any call made
    /// anyway would be addressed to an unowned name, and the bus would start
    /// fcitx5 for it.
    /// </summary>
    private bool NothingToTell => link.Match(_ => false, _ => false, _ => true, _ => true, _ => false);

    /// <summary>Forwarding with fcitx5 behind it.</summary>
    public bool GateActive => Forwarding && !Degraded;

    public InputMethodInfo? CurrentInputMethod { get; private set; }

    /// <summary>
    /// fcitx5's tray icon as last read while the Chat Box had focus, so while
    /// fcitx5 had this context focused: for Mozc, its mode
    /// (<c>fcitx_mozc_direct</c> …). Null until read, without a tray icon, and
    /// on a new context. Another program taking fcitx5's focus while the Chat
    /// Box keeps the game's lends it that program's icon until the next key,
    /// which fcitx5 focuses this context again for.
    /// </summary>
    public string? TrayIcon { get; private set; }

    /// <summary>
    /// The context's state as last taken on the game thread — after each waited
    /// key reply and on each tick — for rendering. The context's own
    /// <c>State</c> (<see cref="IsComposing"/>) is always the freshest; this one only moves on the game thread.
    /// </summary>
    public CompositionState Composition { get; private set; } = CompositionState.Idle;

    /// <summary>Whether fcitx5 owns typed keys right now: there is a preedit or a candidate list.</summary>
    public bool IsComposing => link.Attached?.Client.State.IsComposing ?? false;

    /// <summary>Copies the context's state into <see cref="Composition"/>. Game thread.</summary>
    public void TakeSnapshot() => Composition = link.Attached?.Client.State ?? CompositionState.Idle;

    /// <summary>Chat Box focus as last observed, for the Indicator.</summary>
    public bool ChatBoxFocused => chatBoxFocused;

    /// <summary>What the Indicator shows: Degraded, else the context's input method and Mozc's mode; null until fcitx5 has named an input method.</summary>
    public IndicatorGlyph? IndicatorGlyph =>
        Degraded ? Session.IndicatorGlyph.Degraded
        : CurrentInputMethod is { } im ? Session.IndicatorGlyph.For(im, TrayIcon)
        : null;

    /// <summary>The next committed text, in the order fcitx5 sent it. Drained on the game thread: from the hook after a waited reply, and from the tick.</summary>
    public bool TryTakeCommit(out UserText text) => commits.TryDequeue(out text);

    /// <summary>
    /// The waited call (ADR-0002). Game thread; blocks up to the ask timeout.
    /// <see cref="TimeoutsBeforeDegraded"/> timeouts in a row enter
    /// Degraded(Timeouts); an answer, or entering Degraded, starts the count again.
    /// With nothing to talk to it answers <see cref="KeyAnswer.NotAsked"/>:
    /// no call, no wait, nothing counted.
    /// </summary>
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
            answered = false; // a fault is logged by the client; here it is silence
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

    /// <summary>A key fcitx5 is told about but not asked about: modifier presses, and the release of every press it was told about.</summary>
    public void Tell(KeyEvent key) => link.Reachable?.SendKey(key);

    /// <summary>Mouse selection (ADR-0003): the candidate at <paramref name="index"/> on the current page, as fcitx5's own panel would.</summary>
    public void SelectCandidate(int index) => link.Reachable?.SelectCandidate(index);

    public void NextPage() => link.Reachable?.NextPage();

    public void PreviousPage() => link.Reachable?.PreviousPage();

    /// <summary>
    /// Enter Degraded. One chat line per entry; a worse cause on top of a lesser
    /// one upgrades silently, because lifting it then needs more (a new context
    /// after a bus loss, a new session after the connection died).
    /// </summary>
    private void MarkDegraded(DegradedCause cause)
    {
        if (link.Attached is not { } attached)
            return; // Closed: nothing left to degrade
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

    /// <summary>
    /// Both readers of Chat Box focus — the framework tick and the message hook
    /// — report here; whichever sees an edge first issues the focus calls and
    /// the other sees no edge.
    /// </summary>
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
                    return false; // still gone, or a recreation is under way: stays Degraded
                log("fcitx5 is back; recreating the input context");
                link = busLost with { Recreation = factory.CreateContextAsync(disposal.Token) };
                return false;
            },
            connectionLost: _ => false, // nothing to focus and nothing to recreate: a Reconnect replaces this session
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

    /// <summary>Asks for the tray icon; the answer is kept if the Chat Box still has focus and no later read has started.</summary>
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

    /// <summary>Drains what the reader thread posted, finishes a pending recreation and takes the state snapshot. Once per framework update.</summary>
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
            link = busLost with { Recreation = null }; // stays Degraded; the next focus gain tries again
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

    /// <summary>Stops listening to the context (a late signal from a dead one must not land in the queues).</summary>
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

    /// <summary>Focus lost for good (Reset, FocusOut) and the context destroyed — unless there is <see cref="NothingToTell"/>, when it is only let go. The caller bounds the wait (the plugin's unload budget).</summary>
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
