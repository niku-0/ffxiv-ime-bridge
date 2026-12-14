using System.Text;
using FfxivImeBridge.NativeWrite;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class ChatBoxSpliceTests
{
    private static readonly ChatBoxLimits NoLimits = new(MaxChars: 0, MaxBytes: 0);

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static string Text(SplicePlan.Placed plan) => Encoding.UTF8.GetString(plan.Text);

    private static SplicePlan.Placed.AtCursor AtCursor(SplicePlan plan) => Assert.IsType<SplicePlan.Placed.AtCursor>(plan);

    private static SplicePlan.Placed.AppendedAtEnd Appended(SplicePlan plan) => Assert.IsType<SplicePlan.Placed.AppendedAtEnd>(plan);

    private static SplicePlan.Overflow Refused(SplicePlan plan) => Assert.IsType<SplicePlan.Overflow>(plan);

    [Fact]
    public void Inserts_mid_string_and_puts_the_cursor_after_the_inserted_text()
    {
        var plan = AtCursor(Splice.Plan(Utf8("ab"), cursorIndex: 1, "こんにちは", NoLimits));

        Assert.Equal("aこんにちはb", Text(plan));
        Assert.Equal(1 + Utf8("こんにちは").Length, plan.CursorByteOffset.Value);
        Assert.Equal(6, plan.CursorIndexAfter.Value);
    }

    [Fact]
    public void Inserts_at_the_end()
    {
        var plan = AtCursor(Splice.Plan(Utf8("ab"), cursorIndex: 2, "x", NoLimits));

        Assert.Equal("abx", Text(plan));
        Assert.Equal(3, plan.CursorByteOffset.Value);
    }

    [Fact]
    public void Inserts_into_an_empty_box()
    {
        var plan = AtCursor(Splice.Plan([], cursorIndex: 0, "こ", NoLimits));

        Assert.Equal("こ", Text(plan));
        Assert.Equal(3, plan.CursorByteOffset.Value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Appends_at_the_end_when_the_cursor_is_out_of_range(int cursor)
    {
        var plan = Appended(Splice.Plan(Utf8("ab"), cursor, "x", NoLimits));

        Assert.Equal("abx", Text(plan));
        Assert.Equal(3, plan.CursorByteOffset.Value);
        Assert.Equal(3, plan.CursorIndexAfter.Value);
    }

    [Fact]
    public void The_cursor_index_counts_code_points_not_bytes()
    {
        // "あ" is 3 bytes and one step of the cursor.
        var plan = AtCursor(Splice.Plan(Utf8("あb"), cursorIndex: 1, "x", NoLimits));

        Assert.Equal("あxb", Text(plan));
        Assert.Equal(4, plan.CursorByteOffset.Value);
        Assert.Equal(2, plan.CursorIndexAfter.Value);
    }

    // An auto-translate entry as the Chat Box holds it: 02 2E, a length, the group and key, 03.
    private static readonly byte[] AutoTranslate = [0x02, 0x2E, 0x04, 0x05, 0xF2, 0x01, 0x03];

    [Theory]
    [InlineData(0)]
    [InlineData(7)] // after the entry as the game draws it (its arrows and the phrase), past its bytes' count
    [InlineData(40)] // the game's index is not checked against the raw bytes at all
    public void Leaves_a_box_holding_a_payload_to_the_games_splice_at_the_games_cursor(int cursorIndex)
    {
        byte[] current = [(byte)'a', .. AutoTranslate, (byte)'b'];
        // Not AppendedAtEnd: SetText would leave the input module's copy behind. And no byte offset: it maps onto none.
        var plan = Assert.IsType<SplicePlan.Placed.AtGameCursor>(Splice.Plan(current, cursorIndex, "こんにちは", NoLimits));

        Assert.Equal(cursorIndex + 5, plan.CursorIndexAfter.Value);
        Assert.Equal(current, plan.Text); // the game splices, not the plan
        Assert.Equal("こんにちは", plan.Committed.Reveal());
    }

    [Fact]
    public void A_box_holding_a_payload_still_refuses_an_overflow()
    {
        byte[] current = [.. AutoTranslate, .. Utf8(new string('a', 490))];
        var plan = Splice.Plan(current, cursorIndex: 497, "こんにちは", new ChatBoxLimits(MaxChars: 0, MaxBytes: 500));

        var overflow = Refused(plan);
        Assert.Equal(12, overflow.BytesOver); // 497 + 15 bytes, limit 500
    }

    [Fact]
    public void Refuses_when_the_character_limit_would_be_exceeded()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "こんにちは", new ChatBoxLimits(MaxChars: 5, MaxBytes: 0));

        var overflow = Refused(plan);
        Assert.Equal(3, overflow.CharsOver); // 3 + 5 = 8 code points, limit 5
        Assert.Equal(0, overflow.BytesOver);
    }

    [Fact]
    public void Refuses_when_the_byte_limit_would_be_exceeded()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "こんにちは", new ChatBoxLimits(MaxChars: 0, MaxBytes: 16));

        var overflow = Refused(plan);
        Assert.Equal(0, overflow.CharsOver);
        Assert.Equal(2, overflow.BytesOver); // 3 + 15 = 18 bytes, limit 16
    }

    [Fact]
    public void Fits_exactly_at_the_limit()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "こん", new ChatBoxLimits(MaxChars: 5, MaxBytes: 9));

        Assert.Equal("abcこん", Text(AtCursor(plan)));
    }

    [Theory]
    [InlineData("ab\nc", "abc", 1)]
    [InlineData("a\u0002b\u007Fc\n", "abc", 3)] // U+0002 is the SeString payload start byte
    [InlineData("\r\n", "", 2)]
    public void Drops_control_characters_from_the_commit_before_counting_and_splicing(string committed, string expected, int dropped)
    {
        var plan = AtCursor(Splice.Plan(Utf8("x"), cursorIndex: 1, committed, NoLimits));

        Assert.Equal(expected, plan.Committed.Reveal());
        Assert.Equal(dropped, plan.ControlsDropped);
        Assert.Equal("x" + expected, Text(plan));
        Assert.Equal(1 + Utf8(expected).Length, plan.CursorByteOffset.Value);
    }

    [Fact]
    public void Leaves_a_plain_commit_alone()
    {
        var plan = AtCursor(Splice.Plan(Utf8("ab"), cursorIndex: 1, "こんにちは😀", NoLimits));

        Assert.Equal("こんにちは😀", plan.Committed.Reveal()); // the surrogate pair survives whole
        Assert.Equal(0, plan.ControlsDropped);
        Assert.Equal("aこんにちは😀b", Text(plan));
    }

    [Fact]
    public void Counts_the_limits_against_the_commit_as_it_goes_in()
    {
        // "\n\nxy" is 5 bytes as it arrives and 2 as it is written: it fits.
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "\n\nxy", new ChatBoxLimits(MaxChars: 0, MaxBytes: 5));

        Assert.Equal("abcxy", Text(AtCursor(plan)));
    }

    [Fact]
    public void Counts_code_points_not_utf16_units()
    {
        // 😀 is one code point (4 bytes, 2 UTF-16 units).
        var plan = Splice.Plan([], cursorIndex: 0, "😀😀", new ChatBoxLimits(MaxChars: 2, MaxBytes: 0));

        Assert.IsNotType<SplicePlan.Overflow>(plan);
    }
}

public sealed class CursorIndexTests
{
    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 4)] // after "aあ"
    [InlineData(3, 5)] // end of "aあb"
    public void Code_point_index_to_byte_offset(int index, int expectedOffset)
    {
        Assert.Equal(expectedOffset, CursorIndex.ToByteOffset(Utf8("aあb"), new CodePointIndex(index))?.Value);
    }

    [Fact]
    public void Code_point_index_past_the_end_is_null()
    {
        Assert.Null(CursorIndex.ToByteOffset(Utf8("aあb"), new CodePointIndex(4)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    public void Byte_offset_to_code_point_index(int offset, int expectedIndex)
    {
        Assert.Equal(expectedIndex, CursorIndex.FromByteOffset(Utf8("aあb"), new ByteOffset(offset)).Value);
    }

    [Fact]
    public void Counts_code_points()
    {
        Assert.Equal(3, CursorIndex.CountCodePoints(Utf8("aあb")));
        Assert.Equal(0, CursorIndex.CountCodePoints([]));
    }
}
