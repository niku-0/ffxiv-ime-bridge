using System.Collections.Immutable;
using System.Numerics;

namespace FfxivImeBridge.Rendering;

/// <summary>
/// The Cursor on screen: the cursor node's top-left, its drawn height, the UI
/// scale it is drawn at, and the top of the Chat Box text's line (the text
/// node's, which the game draws its text down from).
/// </summary>
internal readonly record struct CursorAnchor(float X, float Y, float Height, float Scale, float TextTop);

/// <summary>An axis-aligned box in screen pixels.</summary>
internal readonly record struct Rect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    /// <summary>Left and top edges in, right and bottom out, as pixel rects go.</summary>
    public bool Contains(Vector2 point) => point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
}

/// <summary>What a draw op stands for; the overlay picks the colour.</summary>
internal enum Paint
{
    /// <summary>Opaque ground under the preedit and the candidate box.</summary>
    Background,

    /// <summary>The segment being converted (<see cref="Fcitx.TextFormat.Highlight"/>).</summary>
    Highlight,

    /// <summary>Candidate text.</summary>
    Ink,

    /// <summary>The Preedit's text, underlines and strikes: the game's IME colour when it reads, else <see cref="Ink"/>.</summary>
    Preedit,

    /// <summary>The preedit cursor bar.</summary>
    Cursor,

    /// <summary>The selected candidate's row.</summary>
    Selected,

    /// <summary>Aux text and paging marks.</summary>
    Muted,
}

/// <summary>
/// One thing the overlay draws. Closed: <see cref="Match{T}"/> has one function per case.
/// </summary>
internal abstract record DrawOp
{
    private DrawOp() { }

    public abstract T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line);

    public sealed record Fill(Rect Rect, Paint Paint) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => fill(this);
    }

    /// <summary>Text with its top-left at <paramref name="At"/>; <paramref name="Bold"/> is faux (drawn twice, 1 px apart).</summary>
    public sealed record Text(Vector2 At, string Value, Paint Paint, bool Bold) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => text(this);
    }

    /// <summary>A 1 px line.</summary>
    public sealed record Line(Vector2 From, Vector2 To, Paint Paint) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => line(this);
    }
}

/// <summary>
/// How the overlay's font measures: its line height, its ascent (the baseline
/// below a line's top) and the width of a run, all at the drawn size — and
/// <paramref name="ChatAscent"/>, the Chat Box text's own ascent, AXIS at the
/// text node's size: the same as <paramref name="Ascent"/> unless the size
/// override puts the overlay at another size.
/// </summary>
internal readonly record struct TextMetrics(float LineHeight, float Ascent, float ChatAscent, Func<string, float> WidthOf);

/// <summary>
/// The Preedit's vertical placement in one frame, in screen pixels: the text
/// node's top, the cursor node's top, the Preedit's top, its ascent and the
/// chat text's. Its baseline is <see cref="Top"/> + <see cref="Ascent"/>, meant
/// to equal <see cref="TextTop"/> + <see cref="ChatAscent"/>.
/// </summary>
internal readonly record struct PreeditPlacement(float TextTop, float CursorTop, float Top, float Ascent, float ChatAscent)
{
    public float Baseline => Top + Ascent;

    public override string ToString() =>
        $"text node top={TextTop:0.#} cursor node top={CursorTop:0.#}; preedit top={Top:0.#} baseline={Baseline:0.#} (ascent={Ascent:0.##}, chat text ascent={ChatAscent:0.##})";
}

/// <summary>
/// A clickable spot of the candidate box: its rect on screen and what a left
/// press there does. Closed: <see cref="Match{T}"/> has one function per case,
/// and only <see cref="SelectCandidate"/> has a candidate index.
/// </summary>
internal abstract record HitRegion
{
    private HitRegion(Rect rect) => Rect = rect;

    public Rect Rect { get; }

    /// <summary>The same spot, on screen at <paramref name="rect"/>.</summary>
    public abstract HitRegion At(Rect rect);

    public abstract T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage);

    /// <summary>A candidate row or cell: <c>SelectCandidate(<see cref="Candidate"/>)</c>.</summary>
    public sealed record SelectCandidate : HitRegion
    {
        public SelectCandidate(Rect rect, int candidate)
            : base(rect) => Candidate = candidate;

        /// <summary>The candidate's index on the current page.</summary>
        public int Candidate { get; }

        public override HitRegion At(Rect rect) => new SelectCandidate(rect, Candidate);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) =>
            selectCandidate(this);
    }

    /// <summary>The <c>▲</c> mark.</summary>
    public sealed record PreviousPage : HitRegion
    {
        public PreviousPage(Rect rect)
            : base(rect) { }

        public override HitRegion At(Rect rect) => new PreviousPage(rect);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) =>
            previousPage(this);
    }

    /// <summary>The <c>▼</c> mark.</summary>
    public sealed record NextPage : HitRegion
    {
        public NextPage(Rect rect)
            : base(rect) { }

        public override HitRegion At(Rect rect) => new NextPage(rect);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) => nextPage(this);
    }
}

/// <summary>Where a point falls on what a frame drew.</summary>
internal enum HitZone
{
    Outside,
    Preedit,
    CandidateBox,
}

/// <summary>
/// What one frame draws: <see cref="Nothing"/>, or a <see cref="Showing"/>
/// plan with the ops in order, the preedit box, the candidate box (null when
/// there is nothing to list) and the clickable spots inside it, in drawing
/// order. The <see cref="Capture.MouseGate"/> hit-tests the last frame's plan.
/// Closed: <see cref="Match{T}"/> has one function per case.
/// </summary>
internal abstract record CompositionPlan
{
    private CompositionPlan() { }

    /// <summary>A frame that draws nothing.</summary>
    public static readonly CompositionPlan Nothing = new NothingDrawn();

    public abstract T Match<T>(Func<NothingDrawn, T> nothing, Func<Showing, T> showing);

    /// <summary>The candidate box wins where the two overlap (it is drawn over the preedit).</summary>
    public abstract HitZone ZoneAt(Vector2 point);

    /// <summary>The region under the point, or null over the padding, the aux lines or outside the box.</summary>
    public abstract HitRegion? RegionAt(Vector2 point);

    public sealed record NothingDrawn : CompositionPlan
    {
        public override T Match<T>(Func<NothingDrawn, T> nothing, Func<Showing, T> showing) => nothing(this);

        public override HitZone ZoneAt(Vector2 point) => HitZone.Outside;

        public override HitRegion? RegionAt(Vector2 point) => null;
    }

    public sealed record Showing : CompositionPlan
    {
        public Showing(ImmutableArray<DrawOp> ops, Rect preeditBox, Rect? candidateBox, ImmutableArray<HitRegion> hitRegions)
        {
            Ops = ops;
            PreeditBox = preeditBox;
            CandidateBox = candidateBox;
            HitRegions = hitRegions;
        }

        public ImmutableArray<DrawOp> Ops { get; }
        public Rect PreeditBox { get; }
        public Rect? CandidateBox { get; }
        public ImmutableArray<HitRegion> HitRegions { get; }

        public override T Match<T>(Func<NothingDrawn, T> nothing, Func<Showing, T> showing) => showing(this);

        public override HitZone ZoneAt(Vector2 point) =>
            CandidateBox is { } box && box.Contains(point) ? HitZone.CandidateBox
            : PreeditBox.Contains(point) ? HitZone.Preedit
            : HitZone.Outside;

        public override HitRegion? RegionAt(Vector2 point)
        {
            foreach (var region in HitRegions)
            {
                if (region.Rect.Contains(point))
                    return region;
            }
            return null;
        }
    }
}
