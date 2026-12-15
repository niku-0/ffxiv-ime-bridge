using System.Text;
using FfxivImeBridge.NativeWrite;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class WriteReportTests
{
    private const string Draft = "/tell Someone@World ";
    private const string Committed = "こんばんは";
    private static readonly ChatBoxLimits FiveHundredBytes = new(0, 500);

    private static SplicePlan Plan(string draft, int cursorIndex, string committed) =>
        Splice.Plan(Encoding.UTF8.GetBytes(draft), cursorIndex, committed, FiveHundredBytes);

    private static WriteReport Written(string committed = Committed) =>
        new WriteReport.Written(Fields.ChatBox, new UserText(committed), Assert.IsAssignableFrom<SplicePlan.Placed>(Plan(Draft, Draft.Length, committed)));

    [Fact]
    public void The_summary_of_a_write_names_neither_the_committed_text_nor_the_chat_box()
    {
        var summary = Written().Summary;

        Assert.DoesNotContain(Committed, summary, StringComparison.Ordinal);
        Assert.DoesNotContain(Draft, summary, StringComparison.Ordinal);
    }

    [Fact]
    public void The_summary_carries_the_outcome_where_the_text_went_and_its_counts_instead()
    {
        var summary = Written().Summary;

        Assert.Equal("Written: InsertText at byte 20; text 15 bytes / 5 code points", summary);
    }

    [Fact]
    public void A_write_with_an_unusable_cursor_says_it_was_appended()
    {
        var report = new WriteReport.Written(
            Fields.ChatBox,
            new UserText(Committed),
            Assert.IsAssignableFrom<SplicePlan.Placed>(Plan(Draft, cursorIndex: Draft.Length + 1, Committed))
        );

        Assert.Equal("appended at the end with SetText (cursor unusable)", report.Detail);
    }

    [Fact]
    public void A_write_into_a_box_holding_an_auto_translate_entry_says_it_went_in_at_the_games_cursor()
    {
        byte[] draft = [0x02, 0x2E, 0x04, 0x05, 0xF2, 0x01, 0x03];
        var report = new WriteReport.Written(
            Fields.ChatBox,
            new UserText(Committed),
            Assert.IsAssignableFrom<SplicePlan.Placed>(Splice.Plan(draft, cursorIndex: 7, Committed, FiveHundredBytes))
        );

        Assert.Equal("InsertText at the game's cursor, index 7 (the box holds auto-translate entries)", report.Detail);
    }

    [Theory]
    [InlineData("こん\nばんは", "15 bytes / 5 code points (1 control character dropped)")]
    [InlineData("こん\nばん\tは", "15 bytes / 5 code points (2 control characters dropped)")]
    public void The_summary_counts_the_text_as_it_went_in_and_says_what_was_dropped(string committed, string expected)
    {
        var report = Written(committed);

        Assert.Equal(Committed, report.Committed.Reveal());
        Assert.Contains($"text {expected}", report.Summary, StringComparison.Ordinal);
        Assert.Contains("InsertText at byte 20", report.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_says_by_how_much_without_the_text()
    {
        var plan = Assert.IsType<SplicePlan.Overflow>(Plan(new string('a', 495), 495, Committed));
        var report = new WriteReport.Refused(Fields.ChatBox, new UserText(Committed), plan, FiveHundredBytes);

        Assert.DoesNotContain(Committed, report.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(Committed, report.Detail, StringComparison.Ordinal);
        Assert.Contains("over the limit of 500 bytes", report.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_full_report_carries_the_text_for_debug_and_the_debug_tab()
    {
        var report = Written().ToString();

        Assert.Contains($"\"{Committed}\" Written: InsertText at byte 20", report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_report_for_a_field_other_than_the_chat_box_never_prints_the_typed_text()
    {
        var plan = Assert.IsAssignableFrom<SplicePlan.Placed>(Plan("", 0, "秘密"));
        var report = new WriteReport.Written(Fields.MarketSearch, new UserText("秘密"), plan);

        Assert.DoesNotContain("秘密", report.ToString());
        Assert.DoesNotContain("秘密", report.Shown);
    }

    [Fact]
    public void A_chat_box_report_still_shows_the_text_it_wrote()
    {
        Assert.Contains(Committed, Written().ToString());
    }
}
