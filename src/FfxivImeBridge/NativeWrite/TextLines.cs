namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The game stores a line break as <c>\n</c>; a field with no break is one line.
/// </summary>
internal static class TextLines
{
    private const byte LineBreak = (byte)'\n';

    public static int Count(ReadOnlySpan<byte> text) => 1 + text.Count(LineBreak);

    public static LinePosition? Locate(ReadOnlySpan<byte> text, CodePointIndex? cursor)
    {
        var at = cursor is { } index ? CursorIndex.ToByteOffset(text, index) : null;
        if (at is not { } offset)
            return null;
        var before = text[..offset.Value];
        var start = before.LastIndexOf(LineBreak) + 1;
        return new LinePosition(before.Count(LineBreak), new ByteOffset(start), offset);
    }

    public static bool CursorAtLineStart(ReadOnlySpan<byte> text, CodePointIndex? cursor) => Locate(text, cursor) is { } at && at.LineStart == at.Cursor;
}

/// <param name="Line">Zero-based line of the Cursor, counted in line breaks, not in wrapped rows.</param>
internal readonly record struct LinePosition(int Line, ByteOffset LineStart, ByteOffset Cursor);
