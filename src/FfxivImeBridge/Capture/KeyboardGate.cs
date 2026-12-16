using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Session;

namespace FfxivImeBridge.Capture;

internal readonly record struct CommandPlace(bool AtStart, int Line);

internal sealed class KeyboardGate
{
    /// <summary>PC set-1 scancode of the key left of 1, whatever the layout prints on it.</summary>
    public const int DefaultToggleScanCode = 0x29;

    private readonly IKeyStateReader keyState;
    private readonly Func<TextFieldId, CommandPlace> commandPlace;
    private TextFieldId? bypassField;
    private int bypassLine;
    private readonly Press[] presses = Enumerable.Repeat(Press.Idle, 256).ToArray();
    private VirtualKey? charsBelongTo;
    private bool bypass;
    private Action<ToggleKey?>? capture;

    public KeyboardGate(IKeyStateReader keyState, Func<TextFieldId, CommandPlace> commandPlace)
    {
        this.keyState = keyState;
        this.commandPlace = commandPlace;
    }

    public bool Capturing => capture is not null;

    public void BeginCapture(Action<ToggleKey?> onCaptured) => capture = onCaptured;

    public void CancelCapture() => capture = null;

    private static ForwardingSession? Acting(ForwardingSession? session) => session is { GateActive: true } ? session : null;

    public GateDecision.Keyboard Decide(ForwardingSession? session, ToggleKey toggleKey, KeyMessage message, TextFieldId? field)
    {
        var modifiers = keyState.Read();
        return message.Match(
            notKeyboard: _ => new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.NotKeyboard),
            keyDown: down => DecideDown(session, toggleKey, down, modifiers, field),
            keyUp: up => DecideRelease(up, modifiers),
            character: character => DecideChar(session, character, modifiers, field),
            surrogateHalf: _ => DecideSurrogateHalf(),
            deadChar: dead => DecideDeadChar(session, dead, modifiers)
        );
    }

    private GateDecision.Keyboard DecideDown(
        ForwardingSession? acting,
        ToggleKey toggleKey,
        KeyMessage.Key.Down message,
        Modifiers modifiers,
        TextFieldId? field
    )
    {
        var decision = DecidePress(acting, toggleKey, message, modifiers, field);
        var unheard = decision.Rule is KeyboardRule.Skipped or KeyboardRule.Toggle or KeyboardRule.Captured;
        if (unheard && modifiers.Shift && field is not null && Acting(acting) is { } session)
            BreakModifierTap(session, KeyTranslation.ReleaseOf(message, modifiers));
        return decision;
    }

    private GateDecision.Keyboard DecidePress(
        ForwardingSession? acting,
        ToggleKey toggleKey,
        KeyMessage.Key.Down message,
        Modifiers modifiers,
        TextFieldId? field
    )
    {
        var vk = message.VirtualKey;
        var keyClass = KeyTranslation.Classify(message, modifiers);
        var held = presses[vk.Value];
        charsBelongTo = vk;

        if (capture is { } onCaptured && keyClass != KeyClass.Modifier)
        {
            capture = null;
            presses[vk.Value] = new Press.Decided(GateVerdict.Swallow);
            onCaptured(vk.Value == VirtualKey.Code.Escape ? null : new ToggleKey(ToggleKey.FromHeld(modifiers.For(message)), message.Set1ScanCode));
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.Captured, keyClass);
        }

        // A plain repeat asked would reach Mozc, whose jp layout reads 0x29 as Hankaku/Zenkaku.
        if (held.IsToggled && message.IsRepeat)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.FollowsPress, keyClass);

        if (field is not null && toggleKey.Matches(modifiers.For(message), message.Set1ScanCode))
        {
            presses[vk.Value] = new Press.Toggled();
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.Toggle, keyClass);
        }

        if (field is null || Acting(acting) is not { } session)
        {
            presses[vk.Value] = new Press.Untouched();
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive, keyClass);
        }

        if (field.TakesCommands && vk.Value is VirtualKey.Code.Return or VirtualKey.Code.Escape)
            bypass = false;

        switch (keyClass)
        {
            case KeyClass.Modifier:
                var modifier = KeyTranslation.FromKey(message, modifiers)
                    ?? throw new InvalidOperationException("A modifier key-up or keydown always translates.");
                session.Tell(modifier);
                presses[vk.Value] = new Press.Decided(GateVerdict.Pass, new SentKey(session, modifier));
                return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Modifier, keyClass);

            case KeyClass.Printing:
                presses[vk.Value] = new Press.Provisional();
                return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.Provisional, keyClass);

            case KeyClass.Fixed when KeyTranslation.SkipsOutsideComposition(message, modifiers) && !session.IsComposing:
                presses[vk.Value] = new Press.Decided(GateVerdict.Pass);
                return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Skipped, keyClass);

            case KeyClass.Fixed:
            default:
                var key = KeyTranslation.FromKey(message, modifiers) ?? throw new InvalidOperationException("A fixed key is translated at its keydown.");
                var decision = Ask(session, key, keyClass);
                presses[vk.Value] = new Press.Decided(decision.Verdict, new SentKey(session, key));
                return decision;
        }
    }

    private GateDecision.Keyboard DecideRelease(KeyMessage.Key.Up message, Modifiers modifiers)
    {
        var vk = message.VirtualKey;
        if (charsBelongTo == vk)
            charsBelongTo = null;
        var press = presses[vk.Value];
        presses[vk.Value] = Press.Idle;

        if (press.Sent is { } sent)
            sent.To.Tell(sent.Key.AsRelease());
        return new GateDecision.Keyboard.Unasked(press.Verdict, Following(press), KeyTranslation.Classify(message, modifiers));
    }

    private GateDecision.Keyboard DecideChar(ForwardingSession? acting, KeyMessage.Char message, Modifiers modifiers, TextFieldId? field)
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive);
        var press = presses[vk.Value];

        if (!press.IsProvisional)
            return new GateDecision.Keyboard.Unasked(press.Verdict, Following(press));

        if (Acting(acting) is not { } session)
        {
            presses[vk.Value] = new Press.Decided(GateVerdict.Swallow);
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.FollowsPress, KeyClass.Printing);
        }

        if (field is { TakesCommands: true } && Bypasses(message, session, field))
        {
            BreakModifierTap(session, KeyTranslation.FromChar(message, modifiers));
            presses[vk.Value] = new Press.Decided(GateVerdict.Pass);
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Bypass, KeyClass.Printing);
        }

        var key = KeyTranslation.FromChar(message, modifiers);
        var decision = Ask(session, key, KeyClass.Printing);
        presses[vk.Value] = new Press.Decided(decision.Verdict, new SentKey(session, key));
        return decision;
    }

    private GateDecision.Keyboard DecideSurrogateHalf()
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive);
        var press = presses[vk.Value];
        if (press.IsProvisional)
            presses[vk.Value] = new Press.Decided(GateVerdict.Pass);
        return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, Following(press, KeyboardRule.SurrogateHalf), KeyClass.Printing);
    }

    private GateDecision.Keyboard DecideDeadChar(ForwardingSession? acting, KeyMessage.DeadChar message, Modifiers modifiers)
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive);
        var press = presses[vk.Value];
        if (press.IsProvisional)
        {
            if (Acting(acting) is { } session)
                BreakModifierTap(session, KeyTranslation.FromDeadChar(message, modifiers));
            presses[vk.Value] = new Press.Decided(GateVerdict.Swallow);
        }
        return new GateDecision.Keyboard.Unasked(press.Verdict, press.IsProvisional ? KeyboardRule.DeadChar : Following(press));
    }

    private static KeyboardRule Following(Press press, KeyboardRule rule = KeyboardRule.FollowsPress) => press.IsUntouched ? KeyboardRule.Inactive : rule;

    private bool Bypasses(KeyMessage.Char character, ForwardingSession session, TextFieldId field)
    {
        var place = commandPlace(field);
        if (bypass && (place.AtStart || field != bypassField || place.Line != bypassLine))
            bypass = false;
        if (!bypass)
        {
            if (character.CodePoint != '/' || !place.AtStart || session.IsComposing)
                return false;
            (bypass, bypassField, bypassLine) = (true, field, place.Line);
            return true;
        }
        if (character.CodePoint == ' ')
            bypass = false;
        return true;
    }

    // fcitx5 reads a modifier pressed and released with no key event between as a tap and, by default, switches
    // input method on a left Shift tap. A release types nothing.
    private static void BreakModifierTap(ForwardingSession session, KeyEvent key) => session.Tell(key.AsRelease());

    private static GateDecision.Keyboard Ask(ForwardingSession session, KeyEvent key, KeyClass keyClass) =>
        session
            .Ask(key)
            .Match<GateDecision.Keyboard>(
                consumed: answer => new GateDecision.Keyboard.Asked(GateVerdict.Swallow, KeyboardRule.Answered, keyClass, answer.WaitMs),
                declined: answer => new GateDecision.Keyboard.Asked(GateVerdict.Pass, KeyboardRule.Answered, keyClass, answer.WaitMs),
                timedOut: answer => new GateDecision.Keyboard.Asked(GateVerdict.Swallow, KeyboardRule.TimedOut, keyClass, answer.WaitMs),
                notAsked: _ => new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Answered, keyClass)
            );

    private readonly record struct SentKey(ForwardingSession To, KeyEvent Key);

    private abstract record Press
    {
        private Press() { }

        public static readonly Press Idle = new Decided(GateVerdict.Pass);

        public abstract T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided);

        public GateVerdict Verdict => Match(_ => GateVerdict.Pass, _ => GateVerdict.Swallow, _ => GateVerdict.Swallow, decided => decided.Where);

        public bool IsUntouched => Match(_ => true, _ => false, _ => false, _ => false);
        public bool IsToggled => Match(_ => false, _ => true, _ => false, _ => false);
        public bool IsProvisional => Match(_ => false, _ => false, _ => true, _ => false);

        public SentKey? Sent => Match(_ => null, _ => null, _ => null, decided => decided.Key);

        public sealed record Untouched : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                untouched(this);
        }

        public sealed record Toggled : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                toggled(this);
        }

        public sealed record Provisional : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                provisional(this);
        }

        public sealed record Decided(GateVerdict Where, SentKey? Key = null) : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                decided(this);
        }
    }
}
