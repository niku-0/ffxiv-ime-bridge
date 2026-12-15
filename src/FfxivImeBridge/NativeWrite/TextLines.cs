namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The game writes a line break as a carriage return (0x0D) and its line finder also stops at a line feed, so either ends a line and a CR LF pair is one break.
/// An auto-translate phrase is <c>02 2E length group key 03</c>, and the game steps over it by its length byte (3 bytes plus the length), so a break byte inside it is no break; the length byte itself can be 0x03.
/// </summary>
internal static class TextLines
{
    private const byte CarriageReturn = 0x0D;
    private const byte LineFeed = 0x0A;
    private const byte PhraseStart = 0x02;
    private const int PhraseHeader = 3;

    public static List<LineSpan> Spans(ReadOnlySpan<byte> text)
    {
        var spans = new List<LineSpan>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var b = text[i];
            if (b == PhraseStart)
            {
                i = i + 2 < text.Length ? Math.Min(text.Length, i + PhraseHeader + text[i + 2]) - 1 : text.Length;
            }
            else if (b is CarriageReturn or LineFeed)
            {
                spans.Add(new LineSpan(start, i));
                if (b == CarriageReturn && i + 1 < text.Length && text[i + 1] == LineFeed)
                {
                    i++;
                }
                start = i + 1;
            }
        }
        spans.Add(new LineSpan(start, text.Length));
        return spans;
    }

    public static int Count(ReadOnlySpan<byte> text) => Spans(text).Count;

    /// <param name="cursorByte">Where the cursor is in bytes, when the input module says so; the cursor index counts a phrase as drawn, not by its bytes.</param>
    public static LinePosition? Locate(ReadOnlySpan<byte> text, CodePointIndex? cursor, ByteOffset? cursorByte = null)
    {
        var at = cursorByte ?? (cursor is { } index ? CursorIndex.ToByteOffset(text, index) : null);
        if (at is not { } offset || offset.Value > text.Length)
            return null;
        var spans = Spans(text[..offset.Value]);
        return new LinePosition(spans.Count - 1, new ByteOffset(spans[^1].Start), offset);
    }
}

internal readonly record struct LineSpan(int Start, int End);

/// <param name="Line">Zero-based line of the Cursor, counted in line breaks, not in wrapped rows.</param>
internal readonly record struct LinePosition(int Line, ByteOffset LineStart, ByteOffset Cursor);
