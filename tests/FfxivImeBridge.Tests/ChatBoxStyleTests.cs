using System.Numerics;
using FfxivImeBridge.NativeWrite;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class ChatBoxStyleTests
{
    private const uint OpaqueWhite = 0xFFFFFFFF;
    private const uint OpaqueGold = 0xFF40C0FF;

    [Fact]
    public void The_handler_ime_colour_wins_over_the_uld_one_when_set()
    {
        var style = new ChatBoxStyle(FontSizePt: 12, FontType: 0, Scale: 1f, ImeColor: OpaqueWhite, HandlerImeColor: OpaqueGold, CandidateColor: 0);
        Assert.Equal(OpaqueGold, style.ImeColorInUse);

        var unset = style with { HandlerImeColor = null };
        Assert.Equal(OpaqueWhite, unset.ImeColorInUse);

        var zero = style with { HandlerImeColor = 0 };
        Assert.Equal(OpaqueWhite, zero.ImeColorInUse);
    }

    [Fact]
    public void A_readable_ime_colour_becomes_the_preedit_ink()
    {
        var style = new ChatBoxStyle(FontSizePt: 12, FontType: 0, Scale: 1f, ImeColor: OpaqueGold, HandlerImeColor: null, CandidateColor: 0);

        var ink = style.PreeditInk;

        Assert.NotNull(ink);
        Assert.Equal(new Vector4(1f, 0.75294f, 0.25098f, 1f), ink.Value, new Vector4Comparer(0.001f));
    }

    [Theory]
    [InlineData(0x00000000u)]
    [InlineData(0x40FFFFFFu)]
    [InlineData(0xFF000000u)]
    [InlineData(0xFF202020u)]
    public void An_unreadable_ime_colour_leaves_the_preedit_ink_alone(uint rgba)
    {
        var style = new ChatBoxStyle(FontSizePt: 12, FontType: 0, Scale: 1f, ImeColor: rgba, HandlerImeColor: null, CandidateColor: 0);

        Assert.Null(style.PreeditInk);
    }

    private sealed class Vector4Comparer(float tolerance) : IEqualityComparer<Vector4>
    {
        public bool Equals(Vector4 a, Vector4 b) => Vector4.Distance(a, b) <= tolerance;

        public int GetHashCode(Vector4 v) => 0;
    }
}
