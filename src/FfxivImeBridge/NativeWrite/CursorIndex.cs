namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// Converts between the game's cursor index and UTF-8 byte offsets. The index
/// is in code points: with <c>aあ</c> and the cursor at the end it reads 2,
/// not 4.
/// </summary>
internal static class CursorIndex
{
    /// <summary>
    /// The Cursor as the game counts it: the input module's while the Chat Box
    /// is its target (it is focused), else the component's own field. Both are
    /// live and agree when targeted. Null when the game's value is negative: it
    /// points at no position.
    /// </summary>
    public static CodePointIndex? Live(bool isModuleTarget, int moduleCursor, int componentCursor) =>
        CodePointIndex.TryOf(isModuleTarget ? moduleCursor : componentCursor);

    /// <summary>The byte offset the game's index denotes, or null if it does not point into the text.</summary>
    public static ByteOffset? ToByteOffset(ReadOnlySpan<byte> text, CodePointIndex index)
    {
        var seen = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (IsContinuation(text[i]))
                continue;
            if (seen == index.Value)
                return new ByteOffset(i);
            seen++;
        }
        return seen == index.Value ? new ByteOffset(text.Length) : null;
    }

    /// <summary>The game's index for a byte offset that is on a code-point boundary.</summary>
    public static CodePointIndex FromByteOffset(ReadOnlySpan<byte> text, ByteOffset byteOffset) => new(CountCodePoints(text[..byteOffset.Value]));

    public static int CountCodePoints(ReadOnlySpan<byte> text)
    {
        var count = 0;
        foreach (var b in text)
        {
            if (!IsContinuation(b))
                count++;
        }
        return count;
    }

    private static bool IsContinuation(byte b) => (b & 0xC0) == 0x80;
}
