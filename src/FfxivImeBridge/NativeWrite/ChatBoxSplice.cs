using System.Text;

namespace FfxivImeBridge.NativeWrite;

/// <summary>The game's length limits for a text input, as its ULD data states them. 0 = no limit on that axis.</summary>
internal readonly record struct ChatBoxLimits(int MaxChars, int MaxBytes)
{
    /// <summary>
    /// The limits the splice checks: a non-zero handler value wins over the ULD
    /// data, and <c>GetInputMaxLength()</c> stands in for the character limit when
    /// both read 0, so that the check can fire before <c>SetText</c> gets to
    /// truncate. In-game the Chat Box reads MaxByte=500 everywhere and
    /// MaxChar=0: its limit is 500 bytes.
    /// </summary>
    public static ChatBoxLimits Of(int? handlerMaxChar, int? handlerMaxByte, uint maxChar, uint maxByte, uint inputMaxLength) => new(
        handlerMaxChar is > 0 and var chars ? chars : maxChar > 0 ? (int)maxChar : (int)inputMaxLength,
        handlerMaxByte is > 0 and var bytes ? bytes : (int)maxByte);
}

/// <summary>Where a Native Write puts the committed text.</summary>
internal enum SplicePlacement
{
    /// <summary>At the Cursor, whose byte offset into the plain text is known: the game's <c>InsertText</c> after the cursor is moved past it.</summary>
    AtCursor,
    /// <summary>
    /// At the game's own cursor in a Chat Box holding SeString payloads, whose
    /// byte offsets the cursor index does not map onto: the game's
    /// <c>InsertText</c> splices there, and the plan knows only the index the
    /// cursor ends at.
    /// </summary>
    AtGameCursor,
    /// <summary>The cursor is out of range for the plain text: the whole planned text is written with <c>SetText</c>.</summary>
    AppendedAtEnd,
}

/// <summary>
/// The outcome of planning a Native Write: either where the committed text
/// goes and the cursor index it leaves the Cursor at, or an Overflow, in which
/// case the counts say by how much the limit would have been exceeded and
/// nothing is to be written. <see cref="Text"/> is the Chat Box's new text and
/// <see cref="CursorByteOffset"/> the Cursor in it, except at
/// <see cref="SplicePlacement.AtGameCursor"/> and on Overflow, where
/// <see cref="Text"/> is the unchanged input and the offset null.
/// <see cref="Committed"/> is the committed text as it goes in — what the
/// caller must write, since the plan may have dropped control characters from
/// what fcitx5 sent.
/// </summary>
internal sealed record SplicePlan(
    byte[] Text, int? CursorByteOffset, int CursorIndexAfter, string Committed,
    int ControlsDropped, int CharsOver, int BytesOver, SplicePlacement Placement)
{
    public bool IsOverflow => CharsOver > 0 || BytesOver > 0;
    public bool AppendedAtEnd => Placement == SplicePlacement.AppendedAtEnd;
}

/// <summary>
/// Pure splice of committed text into the Chat Box's UTF-8 text. Overflow is
/// decided here, before anything is written, and is never truncated (spec). A
/// cursor index out of range for the text degrades to append-at-end, flagged
/// so the caller can report it. A Chat Box holding SeString payloads
/// (auto-translate entries: <c>0x02 … 0x03</c>) is left to the game's own
/// splice at its own cursor: the index counts the entries as the game draws
/// them, not as their bytes, so it maps onto no byte offset here, but it moves
/// by one per code point of plain text inserted at it. <c>SetText</c> is no
/// fallback there: it leaves the input module's copy of the text behind
/// (<c>.scratch/ffxiv-ime-bridge/issues/04-native-buffer-settext-cursor.md</c>), and that copy is what the game edits and hands back to the
/// component (<c>.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md</c>).
/// </summary>
internal static class ChatBoxSplice
{
    private const byte PayloadStart = 0x02;

    public static SplicePlan Plan(ReadOnlySpan<byte> current, int cursorIndex, string committed, ChatBoxLimits limits)
    {
        var (text, controlsDropped) = WithoutControls(committed);
        var committedBytes = Encoding.UTF8.GetBytes(text);
        var committedCodePoints = CursorIndex.CountCodePoints(committedBytes);

        var charsOver = limits.MaxChars > 0
            ? Math.Max(0, CursorIndex.CountCodePoints(current) + committedCodePoints - limits.MaxChars)
            : 0;
        var bytesOver = limits.MaxBytes > 0
            ? Math.Max(0, current.Length + committedBytes.Length - limits.MaxBytes)
            : 0;

        if (current.Contains(PayloadStart))
            return new SplicePlan(current.ToArray(), null, cursorIndex + committedCodePoints, text, controlsDropped, charsOver, bytesOver, SplicePlacement.AtGameCursor);

        var at = CursorIndex.ToByteOffset(current, cursorIndex);
        var placement = at == null ? SplicePlacement.AppendedAtEnd : SplicePlacement.AtCursor;
        var offset = at ?? current.Length;

        if (charsOver > 0 || bytesOver > 0)
            return new SplicePlan(current.ToArray(), null, CursorIndex.FromByteOffset(current, offset), text, controlsDropped, charsOver, bytesOver, placement);

        var spliced = new byte[current.Length + committedBytes.Length];
        current[..offset].CopyTo(spliced);
        committedBytes.CopyTo(spliced, offset);
        current[offset..].CopyTo(spliced.AsSpan(offset + committedBytes.Length));

        var after = offset + committedBytes.Length;
        return new SplicePlan(spliced, after, CursorIndex.FromByteOffset(spliced, after), text, controlsDropped, 0, 0, placement);
    }

    /// <summary>
    /// fcitx5 can commit any string: a newline, any other C0 control, or
    /// <c>U+0002</c>, the byte a SeString payload starts with. The game's own
    /// <c>InsertText</c> sanitises as well, but the plan tells a buffer
    /// holding <c>0x02</c> by that byte and must not introduce one either. Controls
    /// are single UTF-16 units, so surrogate pairs pass through whole.
    /// </summary>
    private static (string Text, int Dropped) WithoutControls(string committed)
    {
        var dropped = committed.Count(IsControl);
        return dropped == 0 ? (committed, 0) : (string.Concat(committed.Where(c => !IsControl(c))), dropped);
    }

    private static bool IsControl(char c) => c < ' ' || c == '\u007F';
}
