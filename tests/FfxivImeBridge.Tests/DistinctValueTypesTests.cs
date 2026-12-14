using FfxivImeBridge.Capture;
using FfxivImeBridge.NativeWrite;
using Xunit;

namespace FfxivImeBridge.Tests;

/// <summary>Positions, virtual keys and typed text, each its own type, with the range check where the domain has one.</summary>
public class DistinctValueTypesTests
{
    [Fact]
    public void A_code_point_index_is_never_negative() => Assert.Throws<ArgumentOutOfRangeException>(() => new CodePointIndex(-1));

    [Fact]
    public void A_byte_offset_is_never_negative() => Assert.Throws<ArgumentOutOfRangeException>(() => new ByteOffset(-1));

    [Fact]
    public void The_games_negative_cursor_reads_as_no_index()
    {
        Assert.Null(CodePointIndex.TryOf(-1));
        Assert.Equal(0, CodePointIndex.TryOf(0)?.Value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x100)]
    public void A_virtual_key_outside_one_byte_is_refused(int value) => Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualKey(value));

    [Fact]
    public void A_position_counted_in_bytes_is_not_one_counted_in_code_points()
    {
        object bytes = new ByteOffset(3);
        object codePoints = new CodePointIndex(3);

        Assert.NotEqual(bytes, codePoints);
    }

    [Fact]
    public void A_format_specifier_in_an_interpolation_prints_the_number_in_that_format()
    {
        Assert.Equal("1F", $"{new VirtualKey(0x1F):X2}");
        Assert.Equal("C8", $"{new CodePointIndex(200):X2}");
        Assert.Equal("10", $"{new ByteOffset(16):X2}");
        Assert.Equal("0x1F", $"{new VirtualKey(0x1F)}");
    }

    [Fact]
    public void Typed_text_prints_only_its_length_whichever_way_it_is_formatted()
    {
        var text = new UserText("こんにちは");

        Assert.Equal("UserText(5 chars)", text.ToString());
        Assert.Equal("UserText(5 chars)", $"{text}");
        Assert.Equal("UserText(5 chars)", string.Format("{0}", text));
    }

    [Fact]
    public void Typed_text_comes_out_only_through_Reveal() => Assert.Equal("こんにちは", new UserText("こんにちは").Reveal());

    [Fact]
    public void A_write_report_never_prints_the_draft_in_its_log_summary()
    {
        var plan = Assert.IsAssignableFrom<SplicePlan.Placed>(Splice.Plan([], 0, "秘密", new ChatBoxLimits(0, 0)));
        var report = new WriteReport.Written(new UserText("秘密"), plan);

        Assert.DoesNotContain("秘密", report.Summary);
    }
}
