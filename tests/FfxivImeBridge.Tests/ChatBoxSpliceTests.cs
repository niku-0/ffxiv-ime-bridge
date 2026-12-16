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
    [InlineData(40)]
    public void Leaves_a_box_holding_a_payload_to_the_games_splice_at_the_games_cursor(int cursorIndex)
    {
        byte[] current = [(byte)'a', .. AutoTranslate, (byte)'b'];
        var plan = Assert.IsType<SplicePlan.Placed.AtGameCursor>(Splice.Plan(current, cursorIndex, "こんにちは", NoLimits));

        Assert.Equal(cursorIndex + 5, plan.CursorIndexAfter.Value);
        Assert.Equal(current, plan.Text);
        Assert.Equal("こんにちは", plan.Committed.Reveal());
    }

    [Fact]
    public void A_box_holding_a_payload_still_refuses_an_overflow()
    {
        byte[] current = [.. AutoTranslate, .. Utf8(new string('a', 490))];
        var plan = Splice.Plan(current, cursorIndex: 497, "こんにちは", new ChatBoxLimits(MaxChars: 0, MaxBytes: 500));

        var overflow = Refused(plan);
        Assert.Equal(12, overflow.BytesOver);
    }

    [Fact]
    public void Refuses_when_the_character_limit_would_be_exceeded()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "こんにちは", new ChatBoxLimits(MaxChars: 5, MaxBytes: 0));

        var overflow = Refused(plan);
        Assert.Equal(3, overflow.CharsOver);
        Assert.Equal(0, overflow.BytesOver);
    }

    [Fact]
    public void Refuses_when_the_byte_limit_would_be_exceeded()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "こんにちは", new ChatBoxLimits(MaxChars: 0, MaxBytes: 16));

        var overflow = Refused(plan);
        Assert.Equal(0, overflow.CharsOver);
        Assert.Equal(2, overflow.BytesOver);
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

        Assert.Equal("こんにちは😀", plan.Committed.Reveal());
        Assert.Equal(0, plan.ControlsDropped);
        Assert.Equal("aこんにちは😀b", Text(plan));
    }

    [Fact]
    public void Counts_the_limits_against_the_commit_as_it_goes_in()
    {
        var plan = Splice.Plan(Utf8("abc"), cursorIndex: 3, "\n\nxy", new ChatBoxLimits(MaxChars: 0, MaxBytes: 5));

        Assert.Equal("abcxy", Text(AtCursor(plan)));
    }

    [Fact]
    public void Counts_code_points_not_utf16_units()
    {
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
    [InlineData(2, 4)]
    [InlineData(3, 5)]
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

    [Theory]
    [InlineData(0u, 15)]
    [InlineData(20u, 5)]
    public void The_length_told_to_a_field_is_bytes_without_a_character_limit_and_characters_with_one(uint maxChar, int expected) =>
        Assert.Equal(expected, ChatBoxSplice.NoticeLength(Utf8("こんにちは"), maxChar));
}

public sealed class MultiLineSpliceTests
{
    private static readonly ChatBoxLimits Macro = new(MaxChars: 0, MaxBytes: 180, MaxLines: 15, MultiLine: true);

    private const string Phrase = "\u0002\u002E\u0003\u0032\u0041\u0003";

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static string Text(SplicePlan plan) => Encoding.UTF8.GetString(Assert.IsAssignableFrom<SplicePlan.Placed>(plan).Text);

    [Fact]
    public void A_commit_on_a_later_line_leaves_the_breaks_before_and_after_it_alone()
    {
        var plan = Splice.Plan(Utf8("one\rtwo\rthree"), cursorIndex: 6, "こんにちは", Macro);

        Assert.Equal("one\rtwこんにちはo\rthree", Text(plan));
        Assert.Equal(11, Assert.IsAssignableFrom<SplicePlan.Placed>(plan).CursorIndexAfter.Value);
    }

    [Fact]
    public void A_commit_at_the_end_of_a_line_and_at_the_start_of_the_next_keeps_the_break_between()
    {
        var endOfFirst = Splice.Plan(Utf8("ab\rcd"), cursorIndex: 2, "X", Macro);
        var startOfSecond = Splice.Plan(Utf8("ab\rcd"), cursorIndex: 3, "X", Macro);

        Assert.Equal("abX\rcd", Text(endOfFirst));
        Assert.Equal("ab\rXcd", Text(startOfSecond));
    }

    [Fact]
    public void A_macro_of_many_lines_totalling_over_the_byte_limit_still_takes_a_commit_because_the_limit_is_per_line()
    {
        var lines = string.Join("\r", Enumerable.Repeat(new string('あ', 30), 5));

        var plan = Splice.Plan(Utf8(lines), cursorIndex: 0, "い", Macro with { MaxBytes = 94 });

        Assert.StartsWith("い" + new string('あ', 30), Text(plan));
    }

    [Fact]
    public void A_commit_that_pushes_its_line_past_the_byte_limit_is_refused_whole_and_says_per_line()
    {
        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8(new string('あ', 60)), cursorIndex: 60, "い", Macro));

        Assert.Equal(3, plan.BytesOver);
        Assert.Equal("3 bytes (about 1 character) over the limit of 180 bytes a line", Overflow.Describe(plan, Macro));
    }

    [Fact]
    public void The_last_inserted_line_may_be_one_byte_shorter_when_more_lines_follow_it()
    {
        var full = new string('a', 179);

        Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8(full + "\rnext"), cursorIndex: 179, "b", Macro));
        Assert.IsAssignableFrom<SplicePlan.Placed>(Splice.Plan(Utf8(full), cursorIndex: 179, "b", Macro));
    }

    [Fact]
    public void A_full_inserted_line_before_a_break_is_refused_when_text_follows_the_cursor_and_kept_when_none_does()
    {
        var commit = new string('あ', 60) + "\rx";

        Assert.Equal(1, Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8("z"), cursorIndex: 0, commit, Macro)).BytesOver);
        Assert.Equal(new string('あ', 60) + "\rx", Text(Splice.Plan([], cursorIndex: 0, commit, Macro)));
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\rb")]
    public void A_commit_starting_with_a_break_on_an_exactly_full_line_is_refused(string commit)
    {
        var full = new string('a', 180);

        Assert.Equal(1, Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8(full), cursorIndex: 180, commit, Macro)).BytesOver);
    }

    [Fact]
    public void A_commit_starting_with_a_break_is_kept_on_a_line_one_byte_short_of_full()
    {
        var line = new string('a', 179);

        Assert.Equal(line + "\r", Text(Splice.Plan(Utf8(line), cursorIndex: 179, "\r", Macro)));
    }

    [Fact]
    public void A_phrase_on_the_cursor_line_counts_its_bytes_in_that_lines_limit()
    {
        var line = Phrase + new string('a', 173);

        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8(line), cursorIndex: 177, "bc", Macro, cursorByte: Utf8(line).Length));

        Assert.Equal(1, plan.BytesOver);
    }

    [Fact]
    public void A_phrase_on_an_earlier_line_does_not_count_the_bytes_of_the_cursor_line_it_is_not_on()
    {
        var text = Phrase + new string('a', 170) + "\rb";

        var plan = Splice.Plan(Utf8(text), cursorIndex: 3, "いう", Macro, cursorByte: Utf8(text).Length);

        Assert.IsAssignableFrom<SplicePlan.Placed>(plan);
    }

    [Fact]
    public void A_commit_in_a_text_with_a_phrase_is_checked_at_the_modules_cursor_not_at_the_end_of_the_text()
    {
        var text = "ab" + Phrase + "\r" + new string('a', 180);

        var plan = Splice.Plan(Utf8(text), cursorIndex: 3, "x", Macro, cursorByte: 8);

        Assert.IsAssignableFrom<SplicePlan.Placed>(plan);
    }

    [Fact]
    public void A_break_byte_inside_a_phrase_is_not_a_line_in_the_line_limit()
    {
        var limits = Macro with { MaxLines = 2 };
        var text = "a\u0002\u002E\u0003\u0032\r\u0003\rb";

        Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8(text), cursorIndex: 5, "\r", limits, cursorByte: Utf8(text).Length));
        Assert.IsAssignableFrom<SplicePlan.Placed>(Splice.Plan(Utf8("a\u0002\u002E\u0003\u0032\r\u0003"), cursorIndex: 3, "\r", limits, cursorByte: 7));
    }

    [Fact]
    public void A_commit_into_a_text_already_at_the_line_limit_is_kept_when_it_adds_no_line()
    {
        var limits = Macro with { MaxLines = 3 };

        var plan = Splice.Plan(Utf8("a\rb\rc"), cursorIndex: 5, "あ", limits);

        Assert.Equal("a\rb\rcあ", Text(plan));
    }

    [Fact]
    public void A_commit_that_adds_a_line_past_the_limit_is_refused_whole_and_names_the_lines_over()
    {
        var limits = Macro with { MaxLines = 3 };

        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8("a\rb\rc"), cursorIndex: 5, "あ\nい\nう", limits));

        Assert.Equal(2, plan.LinesOver);
        Assert.Equal("2 lines over the limit of 3 lines", Overflow.Describe(plan, limits));
    }

    [Fact]
    public void A_committed_line_break_is_written_as_the_games_carriage_return()
    {
        var plan = Splice.Plan(Utf8("a"), cursorIndex: 1, "あ\r\nい\nう", Macro);

        Assert.Equal("aあ\rい\rう", Text(plan));
    }

    [Fact]
    public void Existing_line_feeds_count_as_lines_and_a_crlf_pair_as_one()
    {
        var limits = Macro with { MaxLines = 3 };

        Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8("a\nb\r\nc"), cursorIndex: 6, "\r", limits));
        Assert.IsAssignableFrom<SplicePlan.Placed>(Splice.Plan(Utf8("a\r\nb"), cursorIndex: 4, "\r", limits));
    }

    [Fact]
    public void A_multi_line_field_without_a_line_limit_keeps_only_text_and_checks_bytes_over_the_whole_text()
    {
        var noLines = new ChatBoxLimits(MaxChars: 0, MaxBytes: 6, MaxLines: 0, MultiLine: true);

        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8("ab"), cursorIndex: 2, "あ\nい", noLines));

        Assert.Equal(2, plan.BytesOver);
        Assert.Equal("abあい", Text(Splice.Plan(Utf8("ab"), cursorIndex: 2, "あ\nい", noLines with { MaxBytes = 0 })));
    }

    [Fact]
    public void Lines_and_characters_over_are_both_stated()
    {
        var limits = new ChatBoxLimits(MaxChars: 5, MaxBytes: 0, MaxLines: 3, MultiLine: true);
        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Utf8("a\rb\rc"), cursorIndex: 5, "\rあ\rい", limits));

        Assert.Equal("4 characters over the limit of 5 characters, 2 lines over the limit of 3 lines", Overflow.Describe(plan, limits));
    }

    [Fact]
    public void A_one_line_field_still_drops_a_committed_line_break_and_counts_no_lines()
    {
        var oneLine = new ChatBoxLimits(MaxChars: 0, MaxBytes: 0, MaxLines: 2, MultiLine: false);

        var plan = Splice.Plan(Utf8("a"), cursorIndex: 1, "あ\nい", oneLine);

        Assert.Equal("aあい", Text(plan));
    }

    [Fact]
    public void Limits_come_from_the_handler_before_the_layout_and_a_multi_line_field_with_lines_has_no_stand_in_character_limit()
    {
        Assert.Equal(new ChatBoxLimits(0, 180, 15, true), ChatBoxLimits.Of(null, null, 0, 180, inputMaxLength: 180, maxLine: 15, multiLine: true));
        Assert.Equal(new ChatBoxLimits(0, 180, 4, true), ChatBoxLimits.Of(null, null, 0, 180, 180, maxLine: 15, multiLine: true, handlerMaxLine: 4));
        Assert.Equal(new ChatBoxLimits(0, 180, 4, true), ChatBoxLimits.Of(null, null, 0, 180, 180, maxLine: 0, multiLine: true, handlerMaxLine: 4));
        Assert.Equal(new ChatBoxLimits(30, 0), ChatBoxLimits.Of(null, null, 30, 0, 0, maxLine: 1, multiLine: false, handlerMaxLine: 9));
        Assert.Equal(new ChatBoxLimits(40, 0, 0, true), ChatBoxLimits.Of(null, null, 0, 0, 40, maxLine: 0, multiLine: true));
    }
}

public sealed class TextLinesTests
{
    private static bool AtLineStart(ReadOnlySpan<byte> text, CodePointIndex? cursor) => TextLines.Locate(text, cursor) is { } at && at.LineStart == at.Cursor;

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Counts_a_line_per_break_plus_one()
    {
        Assert.Equal(1, TextLines.Count([]));
        Assert.Equal(3, TextLines.Count(Utf8("a\rb\r")));
        Assert.Equal(3, TextLines.Count(Utf8("a\nb\n")));
        Assert.Equal(3, TextLines.Count(Utf8("a\r\nb\r\n")));
    }

    [Fact]
    public void Locates_the_cursor_on_a_later_line_by_code_points_not_bytes()
    {
        var at = TextLines.Locate(Utf8("あい\rうえお\rか"), new CodePointIndex(5));

        Assert.Equal(new LinePosition(1, new ByteOffset(7), new ByteOffset(13)), at);
    }

    [Fact]
    public void A_cursor_after_a_break_is_at_a_line_start_and_one_before_it_is_not()
    {
        var text = Utf8("ab\rcd");

        Assert.True(AtLineStart(text, new CodePointIndex(0)));
        Assert.False(AtLineStart(text, new CodePointIndex(2)));
        Assert.True(AtLineStart(text, new CodePointIndex(3)));
        Assert.False(AtLineStart(text, new CodePointIndex(4)));
    }

    [Fact]
    public void The_cursor_in_a_text_with_a_phrase_is_placed_by_its_byte_offset_and_a_break_inside_the_phrase_is_no_line()
    {
        var text = Utf8("a\u0002\u002E\u0003\u0032\r\u0003\rbc");

        var at = TextLines.Locate(text, new CodePointIndex(4), new ByteOffset(text.Length - 1));

        Assert.Equal(1, at?.Line);
        Assert.Equal(text.Length - 2, at?.LineStart.Value);
        Assert.Equal(2, TextLines.Count(text));
    }

    [Fact]
    public void A_line_feed_ends_a_line_for_the_cursor_too()
    {
        Assert.True(AtLineStart(Utf8("ab\ncd"), new CodePointIndex(3)));
        Assert.Equal(1, TextLines.Locate(Utf8("ab\r\ncd"), new CodePointIndex(4))?.Line);
    }

    [Fact]
    public void An_unknown_cursor_is_never_a_line_start()
    {
        Assert.False(AtLineStart(Utf8("ab"), null));
        Assert.False(AtLineStart(Utf8("ab"), new CodePointIndex(9)));
    }
}
