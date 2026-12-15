using FfxivImeBridge.Capture;
using Xunit;
using static FfxivImeBridge.Tests.Messages;

namespace FfxivImeBridge.Tests;

public sealed class TraceTests
{
    private const int ScK = 0x25;

    private static FocusSnapshot In(string addon, bool ime = true) =>
        new(TextInputActive: true, OwnerAddon: addon, UiHidden: false, WindowActive: true, ImeEnabled: ime);

    [Fact]
    public void The_trace_outside_the_chat_box_carries_neither_the_key_nor_the_character()
    {
        var typed = KeyboardCapture.Traceable(Char('か', ScK), In("ItemSearch")).Reveal();
        var key = KeyboardCapture.Traceable(Down(0x4B, ScK), In("ItemSearch")).Reveal();

        Assert.DoesNotContain("か", typed);
        Assert.DoesNotContain("U+", typed);
        Assert.DoesNotContain("vk=", key);
        Assert.DoesNotContain("sc=", key);
    }

    [Fact]
    public void The_trace_outside_any_field_is_redacted_the_same_way()
    {
        Assert.DoesNotContain("U+", KeyboardCapture.Traceable(Char('k', ScK), In("InputString", ime: false)).Reveal());
    }

    [Fact]
    public void The_chat_box_trace_keeps_the_message_in_full()
    {
        var typed = KeyboardCapture.Traceable(Char('k', ScK), In("ChatLog")).Reveal();

        Assert.Contains("U+006B", typed);
    }
}
