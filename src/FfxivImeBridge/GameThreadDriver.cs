using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

/// <summary>What the <see cref="GameThreadDriver"/> reads and acts on in the plugin around it.</summary>
internal interface IGameThreadHost
{
    /// <summary>The live session; null while the ladder is climbing or after it failed.</summary>
    ForwardingSession? Session { get; }

    /// <summary>The chord that flips Forwarding, as the config holds it right now: the settings window may change it between two messages.</summary>
    ToggleKey ToggleKey { get; }

    FocusSnapshot ReadFocus();

    /// <summary>Chat Box focus to the lifecycle, which reconnects on a gain while Inert or dead.</summary>
    void ObserveFocus(bool chatBoxFocused);

    /// <summary>The user's toggle; null flips.</summary>
    void SetForwarding(bool? value);

    /// <summary>Native Write of a Commit into the Chat Box.</summary>
    void Write(UserText text);
}

/// <summary>
/// Everything the game thread does per message and per frame. The hook's
/// keyboard and mouse messages and the framework tick arrive here; the driver
/// hands the Gates the session and Toggle Key as of the message in hand, and
/// settles and drains Commits itself: right after a waited key reply (the
/// state snapshot and any Commit are already in, signals precede the reply, so
/// both are taken before the next message — ADR-0002) and on each tick (a
/// Commit that arrived out of band). A Commit cannot wait for the tick: a later
/// passed key would land in the Chat Box first. Each reader gets its own view of
/// the Composition: the Keyboard Gate the session, whose live state is always
/// the freshest; the Mouse Gate and the overlay the frame snapshot, which only
/// moves here. Not thread-safe: the game's main thread.
/// </summary>
internal sealed class GameThreadDriver(IGameThreadHost host, IKeyStateReader keyState, Func<bool> chatBoxEmpty, Func<CompositionPlan?> lastPlan)
{
    private readonly KeyboardGate keyboardGate = new(keyState, chatBoxEmpty);
    private readonly MouseGate mouseGate = new(lastPlan);

    /// <summary>A "Press a key" capture is waiting for its keydown.</summary>
    public bool CapturingToggleKey => keyboardGate.Capturing;

    /// <summary>The next non-modifier keydown, wherever focus is, goes to <paramref name="onCaptured"/> (null when it was Escape) and is swallowed whole.</summary>
    public void BeginToggleKeyCapture(Action<ToggleKey?> onCaptured) => keyboardGate.BeginCapture(onCaptured);

    public void CancelToggleKeyCapture() => keyboardGate.CancelCapture();

    public FocusSnapshot ReadFocus() => host.ReadFocus();

    /// <summary>The frame snapshot for the overlay: null unless a session exists and the Chat Box is focused.</summary>
    public CompositionState? FrameComposition => host.Session is { ChatBoxFocused: true } session ? session.Composition : null;

    /// <summary>One keyboard message. The Toggle Key's press flips Forwarding here.</summary>
    public (GateDecision.Keyboard Decision, FocusSnapshot Focus) OnKey(KeyMessage message)
    {
        var focus = host.ReadFocus();
        var session = host.Session;
        session?.ObserveFocus(focus.ChatBoxFocused); // a key can reach the hook before the tick has seen a focus gain
        var decision = keyboardGate.Decide(session, host.ToggleKey, message, focus.ChatBoxFocused);
        if (decision.Match(unasked: _ => false, asked: _ => true, mouse: _ => false))
            Settle(session);
        if (decision.Rule == KeyboardRule.Toggle)
            host.SetForwarding(null);
        return (decision, focus);
    }

    /// <summary>One button or wheel message (ADR-0003). Fire-and-forget: fcitx5's answer arrives out of band and the tick renders it.</summary>
    public GateDecision.Mouse OnMouse(MouseMessage message)
    {
        var session = host.Session;
        return mouseGate.Decide(session, session?.Composition ?? CompositionState.Idle, message);
    }

    /// <summary>The framework tick: focus to the lifecycle and the session, the session's own tick, and the drain.</summary>
    public void Tick()
    {
        var focused = host.ReadFocus().ChatBoxFocused;
        host.ObserveFocus(focused);
        if (host.Session is not { } live)
            return;
        live.Tick();
        live.ObserveFocus(focused);
        Drain(live);
    }

    private void Settle(ForwardingSession? session)
    {
        if (session is null)
            return;
        session.TakeSnapshot();
        Drain(session);
    }

    private void Drain(ForwardingSession session)
    {
        while (session.TryTakeCommit(out var text))
            host.Write(text);
    }
}
