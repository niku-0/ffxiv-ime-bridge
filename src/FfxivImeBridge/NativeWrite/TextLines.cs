namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The game writes a line break as a carriage return (0x0D) and its line finder also stops at a line feed, so either ends a line and a CR LF pair is one break.
/// </summary>
internal static class TextLines
{
    private const byte CarriageReturn = 0x0D;
    private const byte LineFeed = 0x0A;

    public static int NextBreak(ReadOnlySpan<byte> text) => text.IndexOfAny(CarriageReturn, LineFeed);

    public static int LineStart(ReadOnlySpan<byte> before) => before.LastIndexOfAny(CarriageReturn, LineFeed) + 1;

    public static int Count(ReadOnlySpan<byte> text)
    {
        var lines = 1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == CarriageReturn || (text[i] == LineFeed && (i == 0 || text[i - 1] != CarriageReturn)))
                lines++;
        }
        return lines;
    }

    public static LinePosition? Locate(ReadOnlySpan<byte> text, CodePointIndex? cursor)
    {
        var at = cursor is { } index ? CursorIndex.ToByteOffset(text, index) : null;
        if (at is not { } offset)
            return null;
        var before = text[..offset.Value];
        return new LinePosition(Count(before) - 1, new ByteOffset(LineStart(before)), offset);
    }
}

/// <param name="Line">Zero-based line of the Cursor, counted in line breaks, not in wrapped rows.</param>
internal readonly record struct LinePosition(int Line, ByteOffset LineStart, ByteOffset Cursor);
