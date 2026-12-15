using Dalamud.Plugin.Services;

namespace FfxivImeBridge.Capture;

internal readonly record struct CaptureTraceEntry(DateTime At, UserText Message, GateDecision Decision, FocusSnapshot Focus)
{
    public override string ToString()
    {
        var (keyClass, asked) = Decision.Match(
            unasked: keyboard => (keyboard.Class, "unasked      "),
            asked: keyboard => (keyboard.Class, $"asked {keyboard.WaitMs, 5:0.0}ms"),
            mouse: _ => ((KeyClass?)null, "unasked      ")
        );
        return $"{At:HH:mm:ss.fff} {Decision.Verdict, -7} {keyClass?.ToString() ?? "-", -9} {Decision.RuleName, -13} {asked} {Message.Reveal()}  [{Focus.OwnerLabel}]";
    }
}

[GameEdge]
internal sealed class KeyboardCapture : IDisposable
{
    private const int TraceCapacity = 200;

    private readonly GameThreadDriver driver;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Queue<CaptureTraceEntry> trace = new(TraceCapacity);
    private readonly MessagePumpHook hook;
    private bool warnedOffThread;

    public KeyboardCapture(GameThreadDriver driver, IGameInteropProvider interop, IFramework framework, IPluginLog log)
    {
        this.driver = driver;
        this.framework = framework;
        this.log = log;
        hook = new MessagePumpHook(interop, OnMessage, OnMouse);
        log.Information("Keyboard capture: DispatchMessageW import hooked");
    }

    public int Seen { get; private set; }
    public int Swallowed { get; private set; }
    public IEnumerable<CaptureTraceEntry> Trace => trace;

    public int Asked { get; private set; }
    public double MaxWaitMs { get; private set; }
    public double MeanWaitMs => Asked == 0 ? 0 : totalWaitMs / Asked;
    private double totalWaitMs;

    public FocusSnapshot ReadFocus() => driver.ReadFocus();

    public bool CapturingToggleKey => driver.CapturingToggleKey;

    public void BeginToggleKeyCapture(Action<ToggleKey?> onCaptured) => driver.BeginToggleKeyCapture(onCaptured);

    public void CancelToggleKeyCapture() => driver.CancelToggleKeyCapture();

    public void ClearTrace()
    {
        trace.Clear();
        Asked = 0;
        MaxWaitMs = 0;
        totalWaitMs = 0;
    }

    private bool OnMessage(KeyMessage message) => Guarded(message, Decide);

    private bool OnMouse(MouseMessage message) => Guarded(message, DecideMouse);

    /// <summary>An exception in a decision would unwind through the game's message loop; fail open instead.</summary>
    private bool Guarded<TMessage>(TMessage message, Func<TMessage, bool> decide)
        where TMessage : class
    {
        try
        {
            return OnMainThread() && decide(message);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Keyboard capture: a {Kind} message passed through after an error", typeof(TMessage).Name);
            return false;
        }
    }

    /// <summary>
    /// Game memory and the draw are only safe on the main thread.
    /// </summary>
    private bool OnMainThread()
    {
        if (framework.IsInFrameworkUpdateThread)
            return true;
        if (!warnedOffThread)
        {
            warnedOffThread = true;
            log.Warning("Keyboard capture: DispatchMessageW called off the framework thread; passing everything through");
        }
        return false;
    }

    private bool Decide(KeyMessage message)
    {
        var (decision, focus) = driver.OnKey(message);
        Record(Traceable(message, focus), decision, focus);

        switch (decision.Rule)
        {
            case KeyboardRule.Captured:
                log.Information("Keyboard capture: Toggle Key capture ended by {Message}", message);
                break;
            case KeyboardRule.SurrogateHalf:
                log.Debug("Keyboard capture: surrogate half {Message} passed unasked", Traceable(message, focus).Reveal());
                break;
            case KeyboardRule.Toggle
            or KeyboardRule.NotKeyboard
            or KeyboardRule.Inactive
            or KeyboardRule.Modifier
            or KeyboardRule.Provisional
            or KeyboardRule.Answered
            or KeyboardRule.TimedOut
            or KeyboardRule.Skipped
            or KeyboardRule.Bypass
            or KeyboardRule.FollowsPress
            or KeyboardRule.DeadChar:
            default:
                break;
        }
        return decision.Verdict != GateVerdict.Pass;
    }

    /// <summary>Typed text is traced only for the Chat Box; any other field gets the message kind, never the key.</summary>
    internal static UserText Traceable(KeyMessage message, FocusSnapshot focus) => new(focus.ChatBoxFocused ? message.ToString() : message.Redacted());

    private bool DecideMouse(MouseMessage message)
    {
        var decision = driver.OnMouse(message);
        if (decision.Acted)
            Record(new UserText(message.ToString()), decision, driver.ReadFocus());
        return decision.Verdict != GateVerdict.Pass;
    }

    private void Record(UserText message, GateDecision decision, FocusSnapshot focus)
    {
        Seen++;
        if (decision.Verdict != GateVerdict.Pass)
            Swallowed++;
        decision.Match(
            unasked: _ => Unit.Value,
            asked: asked =>
            {
                Asked++;
                totalWaitMs += asked.WaitMs;
                if (asked.WaitMs > MaxWaitMs)
                    MaxWaitMs = asked.WaitMs;
                return Unit.Value;
            },
            mouse: _ => Unit.Value
        );
        if (!decision.Acted)
            return;
        if (trace.Count == TraceCapacity)
            trace.Dequeue();
        trace.Enqueue(new CaptureTraceEntry(DateTime.Now, message, decision, focus));
        log.Debug("Keyboard capture: {Verdict} {Rule} {Message} ({Focus})", decision.Verdict, decision.RuleName, message.Reveal(), focus);
    }

    public void Dispose() => hook.Dispose();
}
