namespace FfxivImeBridge.Capture;

internal enum GateVerdict
{
    Pass,

    Swallow,
}

internal enum KeyboardRule
{
    NotKeyboard,

    Inactive,

    Toggle,

    Modifier,

    Provisional,

    Answered,

    TimedOut,

    Skipped,

    Bypass,

    FollowsPress,

    DeadChar,

    SurrogateHalf,

    Captured,
}

internal enum MouseRule
{
    Inactive,

    FollowsPress,

    Outside,

    Preedit,

    Candidate,

    Page,

    CandidateBox,
}

internal abstract record GateDecision
{
    private GateDecision(GateVerdict verdict) => Verdict = verdict;

    public GateVerdict Verdict { get; }

    public abstract bool Acted { get; }

    public abstract string RuleName { get; }

    public abstract T Match<T>(Func<Keyboard.Unasked, T> unasked, Func<Keyboard.Asked, T> asked, Func<Mouse, T> mouse);

    public abstract record Keyboard : GateDecision
    {
        private Keyboard(GateVerdict verdict, KeyboardRule rule, KeyClass? keyClass)
            : base(verdict)
        {
            Rule = rule;
            Class = keyClass;
        }

        public KeyboardRule Rule { get; }

        public KeyClass? Class { get; }

        public sealed override bool Acted => Rule != KeyboardRule.Inactive;
        public sealed override string RuleName => Rule.ToString();

        public sealed record Unasked : Keyboard
        {
            public Unasked(GateVerdict verdict, KeyboardRule rule, KeyClass? keyClass = null)
                : base(verdict, rule, keyClass) { }

            public override T Match<T>(Func<Unasked, T> unasked, Func<Asked, T> asked, Func<Mouse, T> mouse) => unasked(this);
        }

        public sealed record Asked : Keyboard
        {
            public Asked(GateVerdict verdict, KeyboardRule rule, KeyClass keyClass, double waitMs)
                : base(verdict, rule, keyClass) => WaitMs = waitMs;

            public double WaitMs { get; }

            public override T Match<T>(Func<Unasked, T> unasked, Func<Asked, T> asked, Func<Mouse, T> mouse) => asked(this);
        }
    }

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
