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
    public static ChatBoxLimits Of(int? handlerMaxChar, int? handlerMaxByte, uint maxChar, uint maxByte, uint inputMaxLength) =>
        new(
            handlerMaxChar is > 0 and var chars ? chars
                : maxChar > 0 ? (int)maxChar
                : (int)inputMaxLength,
            handlerMaxByte is > 0 and var bytes ? bytes : (int)maxByte
        );
}

/// <summary>
/// The outcome of planning a Native Write: <see cref="Overflow"/>, where the
/// counts say by how much the limit would have been exceeded and nothing is to
/// be written, or one of the placements of the committed text — <see cref="Placed.AtCursor"/>,
/// <see cref="Placed.AtGameCursor"/>, <see cref="Placed.AppendedAtEnd"/> — each holding only
/// the fields that placement has. <see cref="Committed"/> is the committed text
/// as it goes in — what the caller must write, since the plan may have dropped
/// control characters from what fcitx5 sent. Closed: the private constructor keeps every other
/// type from calling it (the cases here are the only ones that do), and <see cref="Match{T}"/> has one function per case.
/// </summary>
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

    /// <summary>The text would not fit: <see cref="CharsOver"/> and <see cref="BytesOver"/> say by how much, and nothing is written.</summary>
    public sealed record Overflow : SplicePlan
    {
        public Overflow(UserText committed, int controlsDropped, int charsOver, int bytesOver)
            : base(committed, controlsDropped)
        {
            CharsOver = charsOver;
            BytesOver = bytesOver;
        }

        public int CharsOver { get; }
        public int BytesOver { get; }

        public override T Match<T>(
            Func<Overflow, T> overflow,
            Func<Placed.AtCursor, T> atCursor,
            Func<Placed.AtGameCursor, T> atGameCursor,
            Func<Placed.AppendedAtEnd, T> appendedAtEnd
        ) => overflow(this);
    }

    /// <summary>A plan that is written: where, the Chat Box's resulting text and the index the Cursor ends at.</summary>
    public abstract record Placed : SplicePlan
    {
        private Placed(byte[] text, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
            : base(committed, controlsDropped)
        {
            Text = text;
            CursorIndexAfter = cursorIndexAfter;
        }

        /// <summary>The Chat Box's new text, except at <see cref="AtGameCursor"/>, where it is the unchanged input.</summary>
        public byte[] Text { get; }

        public CodePointIndex CursorIndexAfter { get; }

        public sealed override T Match<T>(
            Func<Overflow, T> overflow,
            Func<Placed.AtCursor, T> atCursor,
            Func<Placed.AtGameCursor, T> atGameCursor,
            Func<Placed.AppendedAtEnd, T> appendedAtEnd
        ) => Match(atCursor, atGameCursor, appendedAtEnd);

        public abstract T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd);

        /// <summary>At the Cursor, whose byte offset into the plain text is known: the game's <c>InsertText</c> after the cursor is moved past it.</summary>
        public sealed record AtCursor : Placed
        {
            public AtCursor(byte[] text, ByteOffset cursorByteOffset, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) => CursorByteOffset = cursorByteOffset;

            /// <summary>The Cursor in <see cref="Placed.Text"/>.</summary>
            public ByteOffset CursorByteOffset { get; }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) => atCursor(this);
        }

        /// <summary>
        /// At the game's own cursor in a Chat Box holding SeString payloads,
        /// whose byte offsets the cursor index does not map onto: the game's
        /// <c>InsertText</c> splices there, and the plan knows only the index
        /// the cursor ends at.
        /// </summary>
        public sealed record AtGameCursor : Placed
        {
            public AtGameCursor(byte[] text, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) { }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) =>
                atGameCursor(this);
        }

        /// <summary>The cursor is out of range for the plain text: the whole planned text is written with <c>SetText</c>.</summary>
        public sealed record AppendedAtEnd : Placed
        {
            public AppendedAtEnd(byte[] text, ByteOffset cursorByteOffset, CodePointIndex cursorIndexAfter, UserText committed, int controlsDropped)
                : base(text, cursorIndexAfter, committed, controlsDropped) => CursorByteOffset = cursorByteOffset;

            /// <summary>The Cursor in <see cref="Placed.Text"/>.</summary>
            public ByteOffset CursorByteOffset { get; }

            public override T Match<T>(Func<AtCursor, T> atCursor, Func<AtGameCursor, T> atGameCursor, Func<AppendedAtEnd, T> appendedAtEnd) =>
                appendedAtEnd(this);
        }
    }
}

/// <summary>
/// Pure splice of committed text into the Chat Box's UTF-8 text. Overflow is
/// decided here, before anything is written, and is never truncated. A
/// cursor index out of range for the text degrades to append-at-end, flagged
/// so the caller can report it. A Chat Box holding SeString payloads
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

    public static SplicePlan Plan(ReadOnlySpan<byte> current, CodePointIndex? cursorIndex, UserText committed, ChatBoxLimits limits)
    {
        var (text, controlsDropped) = WithoutControls(committed.Reveal());
        var kept = new UserText(text);
        var committedBytes = Encoding.UTF8.GetBytes(text);
        var committedCodePoints = CursorIndex.CountCodePoints(committedBytes);

        var charsOver = limits.MaxChars > 0 ? Math.Max(0, CursorIndex.CountCodePoints(current) + committedCodePoints - limits.MaxChars) : 0;
        var bytesOver = limits.MaxBytes > 0 ? Math.Max(0, current.Length + committedBytes.Length - limits.MaxBytes) : 0;

        if (current.Contains(PayloadStart))
        {
            return charsOver > 0 || bytesOver > 0
                ? new SplicePlan.Overflow(kept, controlsDropped, charsOver, bytesOver)
                : new SplicePlan.Placed.AtGameCursor(current.ToArray(), (cursorIndex ?? default).Plus(committedCodePoints), kept, controlsDropped);
        }

        var at = cursorIndex is { } index ? CursorIndex.ToByteOffset(current, index) : null;
        var offset = at?.Value ?? current.Length;

        if (charsOver > 0 || bytesOver > 0)
            return new SplicePlan.Overflow(kept, controlsDropped, charsOver, bytesOver);

        var spliced = new byte[current.Length + committedBytes.Length];
        current[..offset].CopyTo(spliced);
        committedBytes.CopyTo(spliced, offset);
        current[offset..].CopyTo(spliced.AsSpan(offset + committedBytes.Length));

        var after = new ByteOffset(offset + committedBytes.Length);
        var afterIndex = CursorIndex.FromByteOffset(spliced, after);
        return at == null
            ? new SplicePlan.Placed.AppendedAtEnd(spliced, after, afterIndex, kept, controlsDropped)
            : new SplicePlan.Placed.AtCursor(spliced, after, afterIndex, kept, controlsDropped);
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
