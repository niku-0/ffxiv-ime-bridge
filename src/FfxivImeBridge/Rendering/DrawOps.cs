using System.Collections.Immutable;
using System.Numerics;

namespace FfxivImeBridge.Rendering;

internal readonly record struct CursorAnchor(float X, float Y, float TextTop)
{
    /// <summary>
    /// The cursor marker sits about 2 px above the text it marks (measured in the Chat Box), so a multi-line field's text line is the whole number of line pitches below the text node that is nearest the marker.
    /// </summary>
    public static CursorAnchor OfCursorNode(float x, float y, float textNodeTop, bool multiLine, float linePitch) =>
        new(x, y, multiLine && linePitch > 0 ? textNodeTop + MathF.Round((y - textNodeTop) / linePitch) * linePitch : textNodeTop);

    public static CursorAnchor OfMeasuredText(float nodeX, float nodeTop, float widthInLine, int line, float linePitch) =>
        new(nodeX + widthInLine, nodeTop + line * linePitch, nodeTop + line * linePitch);

    /// <summary>The game's LineSpacing is the whole line height, and 0 means the font size.</summary>
    public static float LinePitch(byte fontSize, byte lineSpacing, float scale) => (lineSpacing == 0 ? fontSize : lineSpacing) * scale;

    public float GlyphTop(float chatAscent, float ascent) => TextTop + chatAscent - ascent;
}

internal readonly record struct Rect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public bool Contains(Vector2 point) => point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
}

internal enum Paint
{
    Background,

    Highlight,

    Ink,

    Preedit,

    Cursor,

    Selected,

    Muted,
}

internal abstract record DrawOp
{
    private DrawOp() { }

    public abstract T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line);

    public sealed record Fill(Rect Rect, Paint Paint) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => fill(this);
    }

    public sealed record Text(Vector2 At, string Value, Paint Paint, bool Bold) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => text(this);
    }

    public sealed record Line(Vector2 From, Vector2 To, Paint Paint) : DrawOp
    {
        public override T Match<T>(Func<Fill, T> fill, Func<Text, T> text, Func<Line, T> line) => line(this);
    }
}

internal readonly record struct TextMetrics(float LineHeight, float Ascent, float ChatAscent, Func<string, float> WidthOf);

internal readonly record struct PreeditPlacement(float TextTop, float CursorTop, float Top, float Ascent, float ChatAscent)
{
    public float Baseline => Top + Ascent;

    public override string ToString() =>
        $"text node top={TextTop:0.#} cursor node top={CursorTop:0.#}; preedit top={Top:0.#} baseline={Baseline:0.#} (ascent={Ascent:0.##}, chat text ascent={ChatAscent:0.##})";
}

internal abstract record HitRegion
{
    private HitRegion(Rect rect) => Rect = rect;

    public Rect Rect { get; }

    public abstract HitRegion At(Rect rect);

    public abstract T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage);

    public sealed record SelectCandidate : HitRegion
    {
        public SelectCandidate(Rect rect, int candidate)
            : base(rect) => Candidate = candidate;

        public int Candidate { get; }

        public override HitRegion At(Rect rect) => new SelectCandidate(rect, Candidate);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) =>
            selectCandidate(this);
    }

    public sealed record PreviousPage : HitRegion
    {
        public PreviousPage(Rect rect)
            : base(rect) { }

        public override HitRegion At(Rect rect) => new PreviousPage(rect);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) =>
            previousPage(this);
    }

    public sealed record NextPage : HitRegion
    {
        public NextPage(Rect rect)
            : base(rect) { }

        public override HitRegion At(Rect rect) => new NextPage(rect);

        public override T Match<T>(Func<SelectCandidate, T> selectCandidate, Func<PreviousPage, T> previousPage, Func<NextPage, T> nextPage) => nextPage(this);
    }
}

internal enum HitZone
{
    Outside,
    Preedit,
    CandidateBox,
}

internal abstract record CompositionPlan
{
    private CompositionPlan() { }

    public static readonly CompositionPlan Nothing = new NothingDrawn();

    public abstract T Match<T>(Func<NothingDrawn, T> nothing, Func<Showing, T> showing);

    public abstract HitZone ZoneAt(Vector2 point);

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
