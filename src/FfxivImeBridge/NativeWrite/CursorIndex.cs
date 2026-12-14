namespace FfxivImeBridge.NativeWrite;

internal static class CursorIndex
{
    /// <summary>
    /// The game keeps the cursor on the input module while the Chat Box is its target, else on the component; both agree when targeted.
    /// </summary>
    public static CodePointIndex? Live(bool isModuleTarget, int moduleCursor, int componentCursor) =>
        CodePointIndex.TryOf(isModuleTarget ? moduleCursor : componentCursor);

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
