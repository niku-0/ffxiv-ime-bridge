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

    bool Composes(TextFieldGroup group);

    void ObserveFocus(TextFieldId? field);

    void SetForwarding(bool? value);

    void Write(TextFieldId field, UserText text);
}

internal sealed class GameThreadDriver(
    IGameThreadHost host,
    IKeyStateReader keyState,
    Func<TextFieldId, CommandPlace> commandPlace,
    Func<CompositionPlan?> lastPlan
)
{
    private readonly KeyboardGate keyboardGate = new(keyState, commandPlace);
    private readonly MouseGate mouseGate = new(lastPlan);

    public bool CapturingToggleKey => keyboardGate.Capturing;

    public void BeginToggleKeyCapture(Action<ToggleKey?> onCaptured) => keyboardGate.BeginCapture(onCaptured);

    public void CancelToggleKeyCapture() => keyboardGate.CancelCapture();

    public FocusSnapshot ReadFocus() => host.ReadFocus();

    public CompositionState? FrameComposition => host.Session is { FieldFocused: true } session ? session.Composition : null;

    public TextFieldId? FocusedField => host.Session?.FocusedField;

    public (GateDecision.Keyboard Decision, FocusSnapshot Focus) OnKey(KeyMessage message)
    {
        var focus = host.ReadFocus();
        var session = host.Session;
        var field = Composable(focus);
        session?.ObserveFocus(field);
        var decision = keyboardGate.Decide(session, host.ToggleKey, message, field);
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
        var focused = Composable(host.ReadFocus());
        host.ObserveFocus(focused);
        if (host.Session is not { } live)
            return;
        live.Tick();
        live.ObserveFocus(focused);
        Drain(live);
    }

    private TextFieldId? Composable(FocusSnapshot focus) => focus.Group is { } group && host.Composes(group) ? focus.Field : null;

    private void Settle(ForwardingSession? session)
    {
        if (session is null)
            return;
        session.TakeSnapshot();
        Drain(session);
    }

    private void Drain(ForwardingSession session)
    {
        while (session.TryTakeCommit(out var commit))
            host.Write(commit.Field, commit.Text);
    }
}
