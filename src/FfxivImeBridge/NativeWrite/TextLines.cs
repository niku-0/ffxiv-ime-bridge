namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The game writes a line break as a carriage return (0x0D) and its line finder also stops at a line feed, so either ends a line and a CR LF pair is one break.
/// An auto-translate phrase (<c>0x02 … 0x03</c>) is one unit to the game, so a break byte inside it is no break.
/// </summary>
internal static class TextLines
{
    private const byte CarriageReturn = 0x0D;
    private const byte LineFeed = 0x0A;
    private const byte PhraseStart = 0x02;
    private const byte PhraseEnd = 0x03;

    public static List<LineSpan> Spans(ReadOnlySpan<byte> text)
    {
        var spans = new List<LineSpan>();
        var start = 0;
        var inPhrase = false;
        for (var i = 0; i < text.Length; i++)
        {
            var b = text[i];
            if (b == PhraseStart)
            {
                inPhrase = true;
            }
            else if (b == PhraseEnd)
            {
                inPhrase = false;
            }
            else if (!inPhrase && b is CarriageReturn or LineFeed)
            {
                spans.Add(new LineSpan(start, i));
                if (b == CarriageReturn && i + 1 < text.Length && text[i + 1] == LineFeed)
                    i++;
                start = i + 1;
            }
        }
        spans.Add(new LineSpan(start, text.Length));
        return spans;
    }

    public static int Count(ReadOnlySpan<byte> text) => Spans(text).Count;

    /// <param name="cursorByte">Where the cursor is in bytes, when the input module says so; a phrase counts as one character in the cursor index, so the index cannot place it.</param>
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
