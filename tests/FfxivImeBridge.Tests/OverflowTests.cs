using System.Text;
using FfxivImeBridge.NativeWrite;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class OverflowTests
{
    private static readonly ChatBoxLimits ChatBox = new(MaxChars: 0, MaxBytes: 500);

    [Fact]
    public void States_bytes_over_and_the_approximate_character_count()
    {
        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Encoding.UTF8.GetBytes(new string('a', 498)), 498, "こんにちは", ChatBox));

        Assert.Equal("13 bytes (about 5 characters) over the limit of 500 bytes", Overflow.Describe(plan, ChatBox));
    }

    [Fact]
    public void A_single_byte_over_is_still_one_character()
    {
        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Encoding.UTF8.GetBytes(new string('a', 500)), 500, "a", ChatBox));

        Assert.Equal("1 byte (about 1 character) over the limit of 500 bytes", Overflow.Describe(plan, ChatBox));
    }

    [Fact]
    public void A_character_limit_is_stated_in_characters()
    {
        var limits = new ChatBoxLimits(MaxChars: 10, MaxBytes: 0);
        var plan = Assert.IsType<SplicePlan.Overflow>(Splice.Plan(Encoding.UTF8.GetBytes("abcdefgh"), 8, "こんにちは", limits));

        Assert.Equal("3 characters over the limit of 10 characters", Overflow.Describe(plan, limits));
    }
}
