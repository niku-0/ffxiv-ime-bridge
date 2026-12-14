using System.Numerics;
using FfxivImeBridge.Capture;
using Xunit;

namespace FfxivImeBridge.Tests;

/// <summary>Mouse messages as Windows packs them (ticket 16): which are filtered, what a press, release and wheel look like.</summary>
public sealed class MouseMessageTests
{
    private const uint MouseMove = 0x0200;
    private const uint MouseHWheel = 0x020E;

    [Theory]
    [InlineData(MouseWindowMessage.LButtonDown, true, (int)MouseButton.Left)]
    [InlineData(MouseWindowMessage.LButtonDblClk, true, (int)MouseButton.Left)]
    [InlineData(MouseWindowMessage.LButtonUp, false, (int)MouseButton.Left)]
    [InlineData(MouseWindowMessage.RButtonDown, true, (int)MouseButton.Right)]
    [InlineData(MouseWindowMessage.RButtonUp, false, (int)MouseButton.Right)]
    [InlineData(MouseWindowMessage.MButtonDown, true, (int)MouseButton.Middle)]
    [InlineData(MouseWindowMessage.MButtonUp, false, (int)MouseButton.Middle)]
    [InlineData(MouseWindowMessage.XButtonDown, true, (int)MouseButton.X)]
    [InlineData(MouseWindowMessage.XButtonUp, false, (int)MouseButton.X)]
    public void Buttons_decode_to_a_press_or_release_of_their_button(uint message, bool isPress, int button) // ints: the enums are internal, a public theory cannot name them
    {
        var m = MouseMessage.Of(message, 0, new Vector2(10, 20));

        var decoded = m.Match(
            notMouse: _ => ((bool?)null, (MouseButton?)null),
            press: p => (true, p.Button),
            release: r => (false, r.Button),
            wheel: _ => ((bool?)null, (MouseButton?)null)
        );
        Assert.Equal((isPress, (MouseButton)button), decoded);
    }

    [Fact]
    public void The_wheel_carries_its_signed_delta_in_the_high_word()
    {
        var up = Assert.IsType<MouseMessage.Wheel>(MouseMessage.Of(MouseWindowMessage.MouseWheel, (nuint)(120 << 16), Vector2.Zero));
        var down = Assert.IsType<MouseMessage.Wheel>(MouseMessage.Of(MouseWindowMessage.MouseWheel, unchecked((nuint)(uint)(-120 << 16)), Vector2.Zero));

        Assert.Equal(120, up.Delta);
        Assert.Equal(-120, down.Delta);
    }

    [Fact]
    public void A_point_is_the_signed_low_and_high_words_of_lparam()
    {
        Assert.Equal(new Vector2(300, 1200), MouseMessage.PointOf((1200 << 16) | 300));
        Assert.Equal(new Vector2(-5, 7), MouseMessage.PointOf(unchecked((nint)(uint)((7 << 16) | 0xFFFB))));
    }

    [Fact]
    public void Buttons_and_the_wheel_are_filtered_and_moves_are_not()
    {
        Assert.True(MouseWindowMessage.IsFiltered(MouseWindowMessage.LButtonDown));
        Assert.True(MouseWindowMessage.IsFiltered(MouseWindowMessage.XButtonDblClk));
        Assert.True(MouseWindowMessage.IsFiltered(MouseWindowMessage.MouseWheel));
        Assert.False(MouseWindowMessage.IsFiltered(MouseMove));
        Assert.False(MouseWindowMessage.IsFiltered(MouseHWheel));
        Assert.False(MouseWindowMessage.IsFiltered(WindowMessage.KeyDown));
    }

    [Fact]
    public void Prints_the_message_and_the_point()
    {
        Assert.Equal("LBUTTONDOWN (10,20)", MouseMessage.Of(MouseWindowMessage.LButtonDown, 0, new Vector2(10, 20)).ToString());
        Assert.Equal("MOUSEWHEEL +120 (0,0)", MouseMessage.Of(MouseWindowMessage.MouseWheel, (nuint)(120 << 16), Vector2.Zero).ToString());
    }
}
