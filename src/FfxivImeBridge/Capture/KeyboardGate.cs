using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Session;

namespace FfxivImeBridge.Capture;

/// <summary>
/// The Gate: decides, one message at a time and synchronously, whether a
/// keyboard message reaches the game — by asking fcitx5 (ADR-0002) while the
/// session passed to <see cref="Decide"/> has its gate active and the Chat Box is focused. What
/// holds regardless of fcitx5's answers:
/// <list type="bullet">
/// <item>the game sees a whole keystroke or none of it: a press's chars and its
/// release go where the press finally went (for a printing key, where its
/// <c>WM_CHAR</c> went — the keydown is swallowed provisionally until then);</item>
/// <item>every auto-repeat is a fresh press, decided afresh — save the
/// Toggle Key's, which follow its press;</item>
/// <item>the Toggle Key (<see cref="ToggleKey"/>; by default Alt + the key left of 1,
/// matched by scancode: § on a Nordic layout, ` on US) is swallowed whole
/// before anything is asked, and its press — once per hold — is reported as
/// <see cref="KeyboardRule.Toggle"/>; the owner flips Forwarding;</item>
/// <item>while a capture is on (<see cref="BeginCapture"/>), the next
/// non-modifier keydown is the new chord — or Escape, which cancels — and is
/// swallowed whole, wherever focus is.</item>
/// </list>
/// Not thread-safe: it lives on the game's message pump.
/// </summary>
internal sealed class KeyboardGate
{
    /// <summary>PC set-1 scancode of the key left of 1, whatever the layout prints on it.</summary>
    public const int DefaultToggleScanCode = 0x29;

    private readonly IKeyStateReader keyState;
    private readonly Func<bool> chatBoxEmpty;
    private readonly Press[] presses = Enumerable.Repeat(Press.Idle, 256).ToArray();
    private VirtualKey? charsBelongTo;
    private bool bypass;
    private Action<ToggleKey?>? capture;

    /// <param name="keyState">The modifiers as they stand for the message in hand.</param>
    /// <param name="chatBoxEmpty">Whether the Chat Box holds no text, read at a <c>/</c> (Slash Bypass).</param>
    public KeyboardGate(IKeyStateReader keyState, Func<bool> chatBoxEmpty)
    {
        this.keyState = keyState;
        this.chatBoxEmpty = chatBoxEmpty;
    }

    /// <summary>A "Press a key" capture is waiting for its keydown.</summary>
    public bool Capturing => capture is not null;

    /// <summary>
    /// The next non-modifier keydown, with the Ctrl/Alt/Shift held at it, goes
    /// to <paramref name="onCaptured"/> instead of anywhere else — null when
    /// it was Escape. One keydown only; the chord's modifiers are the caller's
    /// to complete when none was held.
    /// </summary>
    public void BeginCapture(Action<ToggleKey?> onCaptured) => capture = onCaptured;

    /// <summary>Ends a capture without a key; the callback is not called.</summary>
    public void CancelCapture() => capture = null;

    /// <summary>The session while the gate acts at all (<c>Forwarding &amp;&amp; !Degraded</c>); null otherwise.</summary>
    private static ForwardingSession? Acting(ForwardingSession? session) => session is { GateActive: true } ? session : null;

    /// <param name="session">The session that is asked, as of this message; null while there is none (the gate then only knows the toggle chord).</param>
    /// <param name="toggleKey">The chord that flips Forwarding, as the config holds it now; unbound matches nothing.</param>
    public GateDecision.Keyboard Decide(ForwardingSession? session, ToggleKey toggleKey, KeyMessage message, bool chatBoxFocused)
    {
        var modifiers = keyState.Read();
        return message.Match(
            notKeyboard: _ => new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.NotKeyboard),
            keyDown: down => DecidePress(session, toggleKey, down, modifiers, chatBoxFocused),
            keyUp: up => DecideRelease(up, modifiers),
            character: character => DecideChar(session, character, modifiers),
            surrogateHalf: _ => DecideSurrogateHalf(),
            deadChar: _ => DecideDeadChar()
        );
    }

    private GateDecision.Keyboard DecidePress(
        ForwardingSession? acting,
        ToggleKey toggleKey,
        KeyMessage.Key.Down message,
        Modifiers modifiers,
        bool chatBoxFocused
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

        // Held, the chord is one toggle, not a flicker, whatever its modifiers do meanwhile: the repeats,
        // chars and release are eaten. A plain repeat asked would reach Mozc, whose jp layout reads 0x29 as Hankaku/Zenkaku.
        if (held.IsToggled && message.IsRepeat)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.FollowsPress, keyClass);

        if (chatBoxFocused && toggleKey.Matches(modifiers.For(message), message.Set1ScanCode))
        {
            presses[vk.Value] = new Press.Toggled();
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.Toggle, keyClass);
        }

        if (!chatBoxFocused || Acting(acting) is not { } session)
        {
            presses[vk.Value] = new Press.Untouched();
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive, keyClass);
        }

        if (vk.Value is VirtualKey.Code.Return or VirtualKey.Code.Escape)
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

        // Told only if its press was, and to the session that heard the press: fcitx5 never heard of a skipped or unforwarded keydown.
        if (press.Sent is { } sent)
            sent.To.Tell(sent.Key.AsRelease());
        return new GateDecision.Keyboard.Unasked(press.Verdict, Following(press), KeyTranslation.Classify(message, modifiers));
    }

    private GateDecision.Keyboard DecideChar(ForwardingSession? acting, KeyMessage.Char message, Modifiers modifiers)
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive); // no press to follow: the gate did nothing to it
        var press = presses[vk.Value];

        if (!press.IsProvisional)
            return new GateDecision.Keyboard.Unasked(press.Verdict, Following(press));

        // The press is swallowed so far; this char decides it for good — and can only be asked while the gate still acts.
        if (Acting(acting) is not { } session)
        {
            presses[vk.Value] = new Press.Decided(GateVerdict.Swallow);
            return new GateDecision.Keyboard.Unasked(GateVerdict.Swallow, KeyboardRule.FollowsPress, KeyClass.Printing);
        }

        if (Bypasses(message, session))
        {
            presses[vk.Value] = new Press.Decided(GateVerdict.Pass);
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Bypass, KeyClass.Printing);
        }

        var key = KeyTranslation.FromChar(message, modifiers);
        var decision = Ask(session, key, KeyClass.Printing);
        presses[vk.Value] = new Press.Decided(decision.Verdict, new SentKey(session, key));
        return decision;
    }

    /// <summary>A surrogate half cannot be asked or passed alone: both halves pass, as if declined.</summary>
    private GateDecision.Keyboard DecideSurrogateHalf()
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive);
        var press = presses[vk.Value];
        if (press.IsProvisional)
            presses[vk.Value] = new Press.Decided(GateVerdict.Pass);
        return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, Following(press, KeyboardRule.SurrogateHalf), KeyClass.Printing);
    }

    /// <summary>A dead key's own char: swallowed silently with its (provisional) press; the composed character follows the next key.</summary>
    private GateDecision.Keyboard DecideDeadChar()
    {
        if (charsBelongTo is not { } vk)
            return new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Inactive);
        var press = presses[vk.Value];
        if (press.IsProvisional)
            presses[vk.Value] = new Press.Decided(GateVerdict.Swallow);
        return new GateDecision.Keyboard.Unasked(press.Verdict, press.IsProvisional ? KeyboardRule.DeadChar : Following(press));
    }

    /// <summary>
    /// The rule for a message that goes where its press went. A press the gate
    /// never touched keeps its chars and its release <see cref="KeyboardRule.Inactive"/>:
    /// a <c>WM_CHAR</c> carries the character typed, and one typed past an
    /// inactive gate is none of the plugin's business.
    /// </summary>
    private static KeyboardRule Following(Press press, KeyboardRule rule = KeyboardRule.FollowsPress) => press.IsUntouched ? KeyboardRule.Inactive : rule;

    /// <summary>
    /// Slash Bypass: a <c>/</c> into an empty Chat Box with no Composition starts
    /// it, and the command word passes unasked up to and including the space
    /// that ends it; the box reading empty again ends it too (Enter and Escape
    /// end it at their keydown). A <c>/</c> mid-text is ordinary text.
    /// </summary>
    private bool Bypasses(KeyMessage.Char character, ForwardingSession session)
    {
        var empty = chatBoxEmpty();
        if (bypass && empty)
            bypass = false;
        if (!bypass)
        {
            if (character.CodePoint != '/' || !empty || session.IsComposing)
                return false;
            bypass = true;
            return true;
        }
        if (character.CodePoint == ' ')
            bypass = false;
        return true;
    }

    /// <summary>The waited call (ADR-0002): handled ⇒ swallow, declined ⇒ pass, no answer in time ⇒ swallow.</summary>
    private static GateDecision.Keyboard Ask(ForwardingSession session, KeyEvent key, KeyClass keyClass) =>
        session
            .Ask(key)
            .Match<GateDecision.Keyboard>(
                consumed: answer => new GateDecision.Keyboard.Asked(GateVerdict.Swallow, KeyboardRule.Answered, keyClass, answer.WaitMs),
                declined: answer => new GateDecision.Keyboard.Asked(GateVerdict.Pass, KeyboardRule.Answered, keyClass, answer.WaitMs),
                timedOut: answer => new GateDecision.Keyboard.Asked(GateVerdict.Swallow, KeyboardRule.TimedOut, keyClass, answer.WaitMs),
                notAsked: _ => new GateDecision.Keyboard.Unasked(GateVerdict.Pass, KeyboardRule.Answered, keyClass)
            );

    /// <summary>A press fcitx5 was told about, and the session it was told to: its release goes there too.</summary>
    private readonly record struct SentKey(ForwardingSession To, KeyEvent Key);

    /// <summary>
    /// What is known about a key that is down: where it went, and whether chars
    /// and the release still have to be decided. Each case holds only what is
    /// true in it. Closed: <see cref="Match{T}"/> has one function per case.
    /// </summary>
    private abstract record Press
    {
        private Press() { }

        /// <summary>No key held, or its press went by before the gate saw it.</summary>
        public static readonly Press Idle = new Decided(GateVerdict.Pass);

        public abstract T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided);

        /// <summary>Where the key's message goes.</summary>
        public GateVerdict Verdict => Match(_ => GateVerdict.Pass, _ => GateVerdict.Swallow, _ => GateVerdict.Swallow, decided => decided.Where);

        public bool IsUntouched => Match(_ => true, _ => false, _ => false, _ => false);
        public bool IsToggled => Match(_ => false, _ => true, _ => false, _ => false);
        public bool IsProvisional => Match(_ => false, _ => false, _ => true, _ => false);

        /// <summary>The press fcitx5 was told about, whose release goes to the same session.</summary>
        public SentKey? Sent => Match(_ => null, _ => null, _ => null, decided => decided.Key);

        /// <summary>The gate was not acting at the press: its chars and its release are <see cref="KeyboardRule.Inactive"/> too, so nothing typed past the gate is traced.</summary>
        public sealed record Untouched : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                untouched(this);
        }

        /// <summary>The toggle chord: its repeats follow it until its release, whatever the modifiers do meanwhile.</summary>
        public sealed record Toggled : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                toggled(this);
        }

        /// <summary>A printing key whose char has not come yet: swallowed so far, the char decides.</summary>
        public sealed record Provisional : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                provisional(this);
        }

        /// <summary>Decided for good, with the press fcitx5 was told about, if any.</summary>
        public sealed record Decided(GateVerdict Where, SentKey? Key = null) : Press
        {
            public override T Match<T>(Func<Untouched, T> untouched, Func<Toggled, T> toggled, Func<Provisional, T> provisional, Func<Decided, T> decided) =>
                decided(this);
        }
    }
}
