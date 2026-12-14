using System.Numerics;
using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Fcitx.Testing;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;
using Xunit;
using static FfxivImeBridge.Tests.Messages;

namespace FfxivImeBridge.Tests;

/// <summary>
/// The game thread's one driver: what it does per hook message and per tick
/// around the Gates, over the same scripted fcitx5 as the Gates' tests. The
/// plugin around it (Dalamud) is a scripted host.
/// </summary>
public sealed class GameThreadDriverTests
{
    private const int VkReturn = 0x0D;
    private const int VkOem5 = 0xDC;
    private const int ScSection = 0x29;
    private const int ScJ = 0x24;
    private const int VkJ = 0x4A;

    private static readonly CompositionPlan Shown = new CompositionPlan.Showing(
        [],
        new Rect(100, 700, 50, 20),
        new Rect(100, 600, 100, 80),
        [new HitRegion.SelectCandidate(new Rect(104, 604, 92, 20), 0)]
    );

    private readonly FakeFcitx fcitx = new();
    private readonly FakeKeyState keyState = new();
    private readonly ScriptedHost host = new();
    private readonly GameThreadDriver driver;

    public GameThreadDriverTests()
    {
        host.Session = ForwardingSession.OpenAsync(fcitx, _ => { }, _ => { }, askTimeout: TimeSpan.FromMilliseconds(20)).GetAwaiter().GetResult();
        driver = new GameThreadDriver(host, keyState, () => false, () => Shown);
    }

    private FakeInputContext Fcitx => fcitx.Created[^1];

    private sealed class ScriptedHost : IGameThreadHost
    {
        public ForwardingSession? Session { get; set; }
        public ToggleKey ToggleKey { get; set; } = ToggleKey.Default;
        public bool ChatBoxFocused { get; set; } = true;
        public List<bool> ObservedFocus { get; } = new();
        public List<bool?> Toggles { get; } = new();
        public List<string> Written { get; } = new();

        public FocusSnapshot ReadFocus() => new(ChatBoxFocused, ChatBoxFocused ? FocusSnapshot.ChatLogAddon : null, false, true);

        public void ObserveFocus(bool chatBoxFocused) => ObservedFocus.Add(chatBoxFocused);

        public void SetForwarding(bool? value) => Toggles.Add(value);

        public void Write(UserText text) => Written.Add(text.Reveal());
    }

    private void Activate()
    {
        host.Session!.Forwarding = true;
        host.Session.ObserveFocus(chatBoxFocused: true);
    }

    [Fact]
    public void A_waited_key_reply_is_settled_before_the_next_message_the_snapshot_taken_and_a_commit_written()
    {
        // ADR-0002: signals precede the reply, so by the time a waited key returns its commit and state are in.
        Activate();
        Fcitx.Handled = true;
        Fcitx.Compose("こんにちは");
        Fcitx.RaiseCommit("こんにちは");

        var (decision, _) = driver.OnKey(Down(VkReturn, 0x1C));

        Assert.IsType<GateDecision.Keyboard.Asked>(decision);
        Assert.Equal(["こんにちは"], host.Written);
        Assert.False(host.Session!.Composition.Preedit.IsEmpty);
    }

    [Fact]
    public void A_key_reaching_the_hook_before_the_tick_saw_the_focus_gain_focuses_the_context_first()
    {
        host.Session!.Forwarding = true;
        Fcitx.Handled = true;
        Fcitx.Compose("か");
        Assert.DoesNotContain("FocusIn", Fcitx.Calls);

        driver.OnKey(Down(VkReturn, 0x1C));

        Assert.Equal(["FocusIn", "Ask"], Fcitx.Order);
    }

    [Fact]
    public void A_key_that_was_not_asked_leaves_the_commit_and_the_snapshot_for_the_tick()
    {
        Activate();
        Fcitx.Compose("か");
        Fcitx.RaiseCommit("か");

        var (decision, _) = driver.OnKey(Down(0x41, 0x1E)); // Printing keys are not asked at their keydown
        Assert.IsType<GateDecision.Keyboard.Unasked>(decision);
        Assert.Empty(host.Written);
        Assert.True(host.Session!.Composition.Preedit.IsEmpty);

        driver.Tick();

        Assert.Equal(["か"], host.Written);
    }

    [Fact]
    public void The_tick_feeds_focus_to_the_host_and_session_and_writes_a_commit_that_arrived_out_of_band()
    {
        host.ChatBoxFocused = false;
        Fcitx.RaiseCommit("あ");

        driver.Tick();
        host.ChatBoxFocused = true;
        driver.Tick();

        Assert.Equal([false, true], host.ObservedFocus);
        Assert.True(host.Session!.ChatBoxFocused);
        Assert.Equal(["あ"], host.Written);
    }

    [Fact]
    public void The_tick_with_no_session_still_tells_the_host_the_focus()
    {
        host.Session = null;

        driver.Tick();

        Assert.Equal([true], host.ObservedFocus);
        Assert.Empty(host.Written);
    }

    [Fact]
    public void The_toggle_chords_press_flips_forwarding_through_the_host_even_with_no_session()
    {
        host.Session = null;
        keyState.Modifiers = new Modifiers { Alt = true };

        driver.OnKey(SysDown(VkOem5, ScSection));

        Assert.Equal([(bool?)null], host.Toggles);
    }

    [Fact]
    public void The_toggle_key_is_read_from_the_host_for_each_message()
    {
        // The settings window may rebind it between two messages.
        host.Session = null;
        keyState.Modifiers = new Modifiers { Ctrl = true };
        driver.OnKey(Down(VkJ, ScJ));
        Assert.Empty(host.Toggles);

        host.ToggleKey = new ToggleKey(ChordModifiers.Ctrl, ScJ);
        driver.OnKey(Down(VkJ, ScJ));

        Assert.Equal([(bool?)null], host.Toggles);
    }

    [Fact]
    public void The_mouse_acts_on_the_frame_snapshot_not_the_live_state()
    {
        Activate();
        Fcitx.Compose("か"); // live state composing; no snapshot taken yet
        var press = MouseMessage.Of(MouseWindowMessage.LButtonDown, 0, new Vector2(150, 610));

        Assert.Equal(MouseRule.Inactive, driver.OnMouse(press).Rule);

        host.Session!.TakeSnapshot();
        Assert.Equal(MouseRule.Candidate, driver.OnMouse(press).Rule);
        Assert.Equal(["FocusIn", "SelectCandidate 0"], Fcitx.Calls);
    }

    [Fact]
    public void The_overlay_gets_the_frame_snapshot_only_while_the_chat_box_is_focused()
    {
        Assert.Null(driver.FrameComposition);

        Activate();
        Fcitx.Compose("か");
        Assert.True(driver.FrameComposition!.Preedit.IsEmpty); // live state is ahead; the snapshot is the frame's

        host.Session!.TakeSnapshot();
        Assert.False(driver.FrameComposition!.Preedit.IsEmpty);

        host.Session.ObserveFocus(chatBoxFocused: false);
        Assert.Null(driver.FrameComposition);
    }
}
