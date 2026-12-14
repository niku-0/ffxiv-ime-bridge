using FfxivImeBridge.Capture;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class KeyMessageTests
{
    private static nint LParam(int scanCode, bool extended = false, bool alt = false, bool wasDown = false, int repeat = 1) =>
        Messages.LParam(scanCode, extended, alt, wasDown, repeat);

    [Fact]
    public void Parses_a_key_down_with_its_virtual_key_and_scancode()
    {
        var m = Assert.IsType<KeyMessage.Key.Down>(
            KeyMessage.Of(
                WindowMessage.KeyDown,
                0x4B /* K */
                ,
                LParam(0x25)
            )
        );

        Assert.Equal(0x4B, m.VirtualKey.Value);
        Assert.Equal(0x25, m.ScanCode.Value);
        Assert.False(m.IsRepeat);
        Assert.False(m.AltHeld);
        Assert.False(m.IsExtended);
    }

    [Fact]
    public void Reads_repeat_alt_and_extended_bits()
    {
        var m = Assert.IsType<KeyMessage.Key.Down>(
            KeyMessage.Of(WindowMessage.SysKeyDown, 0xDC, LParam(0x29, extended: true, alt: true, wasDown: true, repeat: 3))
        );

        Assert.True(m.IsRepeat);
        Assert.True(m.AltHeld);
        Assert.True(m.IsExtended);
        Assert.Equal(3, m.RepeatCount());
        Assert.True(m.IsSystem());
    }

    [Fact]
    public void Classifies_every_keyboard_message()
    {
        Assert.IsType<KeyMessage.Key.Down>(KeyMessage.Of(WindowMessage.KeyDown, 0, 0));
        Assert.IsType<KeyMessage.Key.Down>(KeyMessage.Of(WindowMessage.SysKeyDown, 0, 0));
        Assert.IsType<KeyMessage.Key.Up>(KeyMessage.Of(WindowMessage.KeyUp, 0, 0));
        Assert.IsType<KeyMessage.Key.Up>(KeyMessage.Of(WindowMessage.SysKeyUp, 0, 0));
        Assert.IsType<KeyMessage.Char>(KeyMessage.Of(WindowMessage.Char, 0, 0));
        Assert.IsType<KeyMessage.Char>(KeyMessage.Of(WindowMessage.SysChar, 0, 0));
        Assert.IsType<KeyMessage.Char>(KeyMessage.Of(WindowMessage.UniChar, 0, 0));
        Assert.IsType<KeyMessage.DeadChar>(KeyMessage.Of(WindowMessage.DeadChar, 0, 0));
        Assert.IsType<KeyMessage.DeadChar>(KeyMessage.Of(WindowMessage.SysDeadChar, 0, 0));
        Assert.IsType<KeyMessage.NotKeyboard>(
            KeyMessage.Of(
                0x0200 /* WM_MOUSEMOVE */
                ,
                0,
                0
            )
        );
    }

    [Fact]
    public void A_char_message_carries_its_code_point()
    {
        var m = Assert.IsType<KeyMessage.Char>(
            KeyMessage.Of(
                WindowMessage.Char,
                0x00E4 /* ä */
                ,
                LParam(0x28)
            )
        );

        Assert.Equal(0x00E4u, m.CodePoint);
        Assert.Equal(0x28, m.ScanCode.Value);
    }

    [Fact]
    public void Describes_itself_for_the_trace()
    {
        Assert.Equal("KEYDOWN vk=0x4B sc=0x25", KeyMessage.Of(WindowMessage.KeyDown, 0x4B, LParam(0x25)).ToString());
        Assert.Equal("SYSKEYDOWN vk=0xDC sc=0x29 alt repeat", KeyMessage.Of(WindowMessage.SysKeyDown, 0xDC, LParam(0x29, alt: true, wasDown: true)).ToString());
        Assert.Equal("CHAR U+00E4 'ä' sc=0x28", KeyMessage.Of(WindowMessage.Char, 0x00E4, LParam(0x28)).ToString());
        Assert.Equal("CHAR U+000D sc=0x1C", KeyMessage.Of(WindowMessage.Char, 0x0D, LParam(0x1C)).ToString());
    }
}
