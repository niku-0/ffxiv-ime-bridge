using System.Text;

namespace FfxivImeBridge.NativeWrite;

/// <summary>The game's length limits for a text input, as its ULD data states them. 0 = no limit on that axis.</summary>
internal readonly record struct ChatBoxLimits(int MaxChars, int MaxBytes, int MaxLines = 0, bool MultiLine = false)
{
    /// <summary>
    /// The limits the splice checks: a non-zero handler value wins over the ULD
    /// data, and <c>GetInputMaxLength()</c> stands in for the character limit when
    /// both read 0, so that the check can fire before <c>SetText</c> gets to
    /// truncate. In-game the Chat Box reads MaxByte=500 everywhere and
    /// MaxChar=0: its limit is 500 bytes.
    /// </summary>
    public static ChatBoxLimits Of(
        int? handlerMaxChar,
        int? handlerMaxByte,
        uint maxChar,
        uint maxByte,
        uint inputMaxLength,
        uint maxLine = 0,
        bool multiLine = false,
        int? handlerMaxLine = null
    )
    {
        var lines = multiLine ? (handlerMaxLine is > 0 and var fromHandler ? fromHandler : (int)maxLine) : 0;
        var chars =
            handlerMaxChar is > 0 and var fromChars ? fromChars
            : maxChar > 0 ? (int)maxChar
            : lines > 0 ? 0
            : (int)inputMaxLength;
        return new ChatBoxLimits(chars, handlerMaxByte is > 0 and var bytes ? bytes : (int)maxByte, lines, multiLine);
    }

    /// <summary>
    /// With a line limit the game applies the byte limit to each line, not to the whole text, and keeps a line break in a commit;
    /// without one it keeps only the first line of a commit.
    /// </summary>
    public bool PerLine => MultiLine && MaxLines > 0;
}

internal abstract record SplicePlan
{
    private SplicePlan(UserText committed, int controlsDropped)
    {
        Committed = committed;
        ControlsDropped = controlsDropped;
    }

    public UserText Committed { get; }
    public int ControlsDropped { get; }

    public abstract T Match<T>(
        Func<Overflow, T> overflow,
        Func<Placed.AtCursor, T> atCursor,
        Func<Placed.AtGameCursor, T> atGameCursor,
        Func<Placed.AppendedAtEnd, T> appendedAtEnd
    );

    public sealed record Overflow : SplicePlan
    {
        public Overflow(UserText committed, int controlsDropped, int charsOver, int bytesOver, int linesOver = 0)
            : base(committed, controlsDropped)
        {
            CharsOver = charsOver;
            BytesOver = bytesOver;
            LinesOver = linesOver;
        }

        public int CharsOver { get; }
        public int BytesOver { get; }
        public int LinesOver { get; }

        public override T Match<T>(
            Func<Overflow, T> overflow,
            Func<Placed.AtCursor, T> atCursor,
            Func<Placed.AtGameCursor, T> atGameCursor,
            Func<Placed.AppendedAtEnd, T> appendedAtEnd
        ) => overflow(this);
    }

    public abstract record Placed : SplicePlan
    {
        private Placed(byte[] text, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
            : base(committed, controlsDropped)
        {
            Text = text;
            CursorIndexAfter = cursorIndexAfter;
        }

        public byte[] Text { get; }

        public CodePointIndex CursorIndexAfter { get; }

        public sealed override T Match<T>(
            Func<Overflow, T> overflow,
            Func<Placed.AtCursor, T> atCursor,
            Func<Placed.AtGameCursor, T> atGameCursor,
            Func<Placed.AppendedAtEnd, T> appendedAtEnd
        ) => Match(atCursor, atGameCursor, appendedAtEnd);

        public abstract T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd);

        public sealed record AtCursor : Placed
        {
            public AtCursor(byte[] text, ByteOffset cursorByteOffset, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) => CursorByteOffset = cursorByteOffset;

            public ByteOffset CursorByteOffset { get; }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) => atCursor(this);
        }

        public sealed record AtGameCursor : Placed
        {
            public AtGameCursor(byte[] text, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) { }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) =>
                atGameCursor(this);
        }

        public sealed record AppendedAtEnd : Placed
        {
            public AppendedAtEnd(byte[] text, ByteOffset cursorByteOffset, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) => CursorByteOffset = cursorByteOffset;

            public ByteOffset CursorByteOffset { get; }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) =>
                appendedAtEnd(this);
        }
    }
}

/// <summary>
/// A Chat Box holding SeString payloads
/// (auto-translate entries: <c>0x02 … 0x03</c>) is left to the game's own
/// splice at its own cursor: the index counts the entries as the game draws
/// them, not as their bytes, so it maps onto no byte offset here, but it moves
/// by one per code point of plain text inserted at it. <c>SetText</c> is no
/// fallback there: it leaves the input module's copy of the text behind
/// (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/04-native-buffer-settext-cursor.md</c>), and that copy is what the game edits and hands back to the
/// component (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md</c>).
/// </summary>
internal static class ChatBoxSplice
{
    private const byte PayloadStart = 0x02;

    private const byte LineBreak = 0x0D;

    public static SplicePlan Plan(ReadOnlySpan<byte> current, CodePointIndex? cursorIndex, UserText committed, ChatBoxLimits limits)
    {
        var (text, controlsDropped) = WithoutControls(committed.Reveal(), limits.PerLine);
        var kept = new UserText(text);
        var committedBytes = Encoding.UTF8.GetBytes(text);
        var committedCodePoints = CursorIndex.CountCodePoints(committedBytes);

        var charsOver = limits.MaxChars > 0 ? Math.Max(0, CursorIndex.CountCodePoints(current) + committedCodePoints - limits.MaxChars) : 0;
        var bytesOver = limits.MaxBytes > 0 && !limits.PerLine ? Math.Max(0, current.Length + committedBytes.Length - limits.MaxBytes) : 0;

        var linesAdded = committedBytes.AsSpan().Count(LineBreak);
        var linesOver = limits.PerLine && linesAdded > 0 ? Math.Max(0, TextLines.Count(current) + linesAdded - limits.MaxLines) : 0;

        if (current.Contains(PayloadStart))
        {
            return charsOver > 0 || bytesOver > 0 || linesOver > 0
                ? new SplicePlan.Overflow(kept, controlsDropped, charsOver, bytesOver, linesOver)
                : new SplicePlan.Placed.AtGameCursor(current.ToArray(), (cursorIndex ?? default).Plus(committedCodePoints), kept, controlsDropped);
        }

        var at = cursorIndex is { } index ? CursorIndex.ToByteOffset(current, index) : null;
        var offset = at?.Value ?? current.Length;

        var spliced = new byte[current.Length + committedBytes.Length];
        current[..offset].CopyTo(spliced);
        committedBytes.CopyTo(spliced, offset);
        current[offset..].CopyTo(spliced.AsSpan(offset + committedBytes.Length));

        if (limits.PerLine && limits.MaxBytes > 0)
            bytesOver = LineBytesOver(spliced, offset, offset + committedBytes.Length, limits.MaxBytes);

        if (charsOver > 0 || bytesOver > 0 || linesOver > 0)
            return new SplicePlan.Overflow(kept, controlsDropped, charsOver, bytesOver, linesOver);

        var after = new ByteOffset(offset + committedBytes.Length);
        var afterIndex = CursorIndex.FromByteOffset(spliced, after);
        return at == null
            ? new SplicePlan.Placed.AppendedAtEnd(spliced, after, afterIndex, kept, controlsDropped)
            : new SplicePlan.Placed.AtCursor(spliced, after, afterIndex, kept, controlsDropped);
    }

    /// <summary>
    /// The game subtracts only the line before and the line after the cursor, and allows one byte less on the last inserted line when more lines follow it.
    /// </summary>
    private static int LineBytesOver(ReadOnlySpan<byte> spliced, int insertStart, int insertEnd, int maxBytes)
    {
        var from = TextLines.LineStart(spliced[..insertStart]);
        var tail = TextLines.NextBreak(spliced[insertEnd..]);
        var to = tail < 0 ? spliced.Length : insertEnd + tail;
        var over = 0;
        var start = from;
        while (true)
        {
            var next = TextLines.NextBreak(spliced[start..to]);
            var last = next < 0;
            var end = last ? to : start + next;
            var limit = last && to < spliced.Length ? maxBytes - 1 : maxBytes;
            over = Math.Max(over, end - start - limit);
            if (last)
                return over;
            start = end + 1;
        }
    }

    /// <summary>
    /// fcitx5 can commit any string: a newline, any other C0 control, or
    /// <c>U+0002</c>, the byte a SeString payload starts with. The game's own
    /// <c>InsertText</c> sanitises as well, but the plan tells a buffer
    /// holding <c>0x02</c> by that byte and must not introduce one either. Controls
    /// are single UTF-16 units, so surrogate pairs pass through whole.
    /// The game writes a line break as a carriage return, so a committed one is written as that.
    /// </summary>
    private static (string Text, int Dropped) WithoutControls(string committed, bool keepLineBreaks)
    {
        if (keepLineBreaks)
            committed = committed.Replace("\r\n", "\r").Replace('\n', '\r');
        var dropped = committed.Count(c => IsDropped(c, keepLineBreaks));
        return dropped == 0 ? (committed, 0) : (string.Concat(committed.Where(c => !IsDropped(c, keepLineBreaks))), dropped);
    }

    private static bool IsDropped(char c, bool keepLineBreaks) => (c < ' ' || c == '\u007F') && !(keepLineBreaks && c == '\r');
}
