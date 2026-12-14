namespace FfxivImeBridge.Capture;

internal enum GateVerdict
{
    /// <summary>Let the game have the message.</summary>
    Pass,

    /// <summary>Drop the message before the game sees it.</summary>
    Swallow,
}

/// <summary>Which rule produced a keyboard verdict; what the trace shows next to it.</summary>
internal enum KeyboardRule
{
    /// <summary>Not a keyboard message.</summary>
    NotKeyboard,

    /// <summary>The gate is not acting (Forwarding off, Degraded, the Chat Box not focused): passed untouched, and not traced. A char or release that follows such a press is Inactive too.</summary>
    Inactive,

    /// <summary>The toggle chord's press, swallowed whole: the owner flips Forwarding. Its repeats, chars and release are <see cref="FollowsPress"/>.</summary>
    Toggle,

    /// <summary>A modifier key: sent, never asked, always passed.</summary>
    Modifier,

    /// <summary>A printing key's keydown: swallowed until its char decides.</summary>
    Provisional,

    /// <summary>Asked, and fcitx5 answered in time — or there was nothing to ask.</summary>
    Answered,

    /// <summary>Asked, and fcitx5 did not answer in time: swallowed (ADR-0002).</summary>
    TimedOut,

    /// <summary>A key on the outside-Composition skip list: passed without asking.</summary>
    Skipped,

    /// <summary>Slash Bypass: passed without asking.</summary>
    Bypass,

    /// <summary>A char or release — or a held toggle chord's repeat: goes where its press went.</summary>
    FollowsPress,

    /// <summary>A dead key's char: swallowed silently; the composed character follows.</summary>
    DeadChar,

    /// <summary>Half a UTF-16 surrogate pair: passed unasked, since a half cannot be asked about alone and no layout under Wine types one.</summary>
    SurrogateHalf,

    /// <summary>Toggle Key capture ("Press a key"): the key that ended it, Escape included, swallowed whole.</summary>
    Captured,
}

/// <summary>Which rule produced a mouse verdict; what the trace shows next to it.</summary>
internal enum MouseRule
{
    /// <summary>The gate is not acting (Forwarding off, Degraded, the Chat Box not focused, no Composition shown): passed untouched, and not traced.</summary>
    Inactive,

    /// <summary>A release goes where its button's press went.</summary>
    FollowsPress,

    /// <summary>A press or the wheel off the overlay, passed untouched.</summary>
    Outside,

    /// <summary>On the preedit, swallowed and inert.</summary>
    Preedit,

    /// <summary>A left press on a candidate, swallowed; <c>SelectCandidate</c> called.</summary>
    Candidate,

    /// <summary>A left press on <c>▲</c>/<c>▼</c> or a wheel notch over the box, swallowed; a page call made.</summary>
    Page,

    /// <summary>Elsewhere in the candidate box (another button, the padding), swallowed and inert.</summary>
    CandidateBox,
}

/// <summary>
/// The verdict on one message and how it was reached: a keyboard decision, one
/// that asked fcitx5 (and so has a wait) or one that did not, or a mouse
/// decision. Closed: <see cref="Match{T}"/> has one function per case.
/// </summary>
internal abstract record GateDecision
{
    private GateDecision(GateVerdict verdict) => Verdict = verdict;

    public GateVerdict Verdict { get; }

    /// <summary>
    /// The gate acted on the message rather than letting it past untouched.
    /// What the trace and the Debug log keep: everything else is the user
    /// typing somewhere that is none of the plugin's business — mail, the FC
    /// board, market search, a tell in another window.
    /// </summary>
    public abstract bool Acted { get; }

    /// <summary>The rule's name, for the trace.</summary>
    public abstract string RuleName { get; }

    public abstract T Match<T>(Func<Keyboard.Unasked, T> unasked, Func<Keyboard.Asked, T> asked, Func<Mouse, T> mouse);

    /// <summary>A keyboard message's decision.</summary>
    public abstract record Keyboard : GateDecision
    {
        private Keyboard(GateVerdict verdict, KeyboardRule rule, KeyClass? keyClass)
            : base(verdict)
        {
            Rule = rule;
            Class = keyClass;
        }

        public KeyboardRule Rule { get; }

        /// <summary>The key's class. For a keydown or key-up, its classified class. <see cref="KeyClass.Printing"/> for the char that decides a provisional press and for a surrogate half after a press. Null for a message that is not keyboard, a dead char, a char or surrogate half with no press before it, and a char whose press is not provisional.</summary>
        public KeyClass? Class { get; }

        public sealed override bool Acted => Rule != KeyboardRule.Inactive;
        public sealed override string RuleName => Rule.ToString();

        /// <summary>fcitx5 was not asked.</summary>
        public sealed record Unasked : Keyboard
        {
            public Unasked(GateVerdict verdict, KeyboardRule rule, KeyClass? keyClass = null)
                : base(verdict, rule, keyClass) { }

            public override T Match<T>(Func<Unasked, T> unasked, Func<Asked, T> asked, Func<Mouse, T> mouse) => unasked(this);
        }

        /// <summary>fcitx5 was asked and <see cref="WaitMs"/> is how long the call took.</summary>
        public sealed record Asked : Keyboard
        {
            public Asked(GateVerdict verdict, KeyboardRule rule, KeyClass keyClass, double waitMs)
                : base(verdict, rule, keyClass) => WaitMs = waitMs;

            public double WaitMs { get; }

            public override T Match<T>(Func<Unasked, T> unasked, Func<Asked, T> asked, Func<Mouse, T> mouse) => asked(this);
        }
    }

    /// <summary>A mouse message's decision.</summary>
    public sealed record Mouse : GateDecision
    {
        public Mouse(GateVerdict verdict, MouseRule rule)
            : base(verdict) => Rule = rule;

        public MouseRule Rule { get; }

        public override bool Acted => Rule != MouseRule.Inactive;
        public override string RuleName => Rule.ToString();

        public override T Match<T>(Func<Keyboard.Unasked, T> unasked, Func<Keyboard.Asked, T> asked, Func<Mouse, T> mouse) => mouse(this);
    }
}
