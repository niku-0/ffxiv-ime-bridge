using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

internal interface IGameThreadHost
{
    ForwardingSession? Session { get; }

    ToggleKey ToggleKey { get; }

    FocusSnapshot ReadFocus();

    void ObserveFocus(bool chatBoxFocused);

    void SetForwarding(bool? value);

    void Write(UserText text);
}

internal sealed class GameThreadDriver(IGameThreadHost host, IKeyStateReader keyState, Func<bool> chatBoxEmpty, Func<CompositionPlan?> lastPlan)
{
    private readonly KeyboardGate keyboardGate = new(keyState, chatBoxEmpty);
    private readonly MouseGate mouseGate = new(lastPlan);

    public bool CapturingToggleKey => keyboardGate.Capturing;

    public void BeginToggleKeyCapture(Action<ToggleKey?> onCaptured) => keyboardGate.BeginCapture(onCaptured);

    public void CancelToggleKeyCapture() => keyboardGate.CancelCapture();

    public FocusSnapshot ReadFocus() => host.ReadFocus();

    public CompositionState? FrameComposition => host.Session is { ChatBoxFocused: true } session ? session.Composition : null;

    public (GateDecision.Keyboard Decision, FocusSnapshot Focus) OnKey(KeyMessage message)
    {
        var focus = host.ReadFocus();
        var session = host.Session;
        session?.ObserveFocus(focus.ChatBoxFocused);
        var decision = keyboardGate.Decide(session, host.ToggleKey, message, focus.ChatBoxFocused);
        if (decision.Match(unasked: _ => false, asked: _ => true, mouse: _ => false))
            Settle(session);
        if (decision.Rule == KeyboardRule.Toggle)
            host.SetForwarding(null);
        return (decision, focus);
    }

    public GateDecision.Mouse OnMouse(MouseMessage message)
    {
        var session = host.Session;
        return mouseGate.Decide(session, session?.Composition ?? CompositionState.Idle, message);
    }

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
