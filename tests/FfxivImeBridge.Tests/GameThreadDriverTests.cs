using System.Numerics;
using FfxivImeBridge.Capture;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;
using Xunit;
using static FfxivImeBridge.Tests.Messages;

namespace FfxivImeBridge.Tests;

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
        driver = new GameThreadDriver(host, keyState, _ => new CommandPlace(false, 0), () => Shown);
    }

    private FakeInputContext Fcitx => fcitx.Created[^1];

    private sealed class ScriptedHost : IGameThreadHost
    {
        public ForwardingSession? Session { get; set; }
        public ToggleKey ToggleKey { get; set; } = ToggleKey.Default;
        public TextFieldId? Field { get; set; } = Fields.ChatBox;
        public bool ChatBoxFocused
        {
            get => Field is { IsChatBox: true };
            set => Field = value ? Fields.ChatBox : null;
        }
        public List<TextFieldId?> ObservedFocus { get; } = new();
        public List<bool?> Toggles { get; } = new();
        public List<string> Written { get; } = new();
        public List<TextFieldId> WrittenTo { get; } = new();

        public HashSet<TextFieldGroup> Off { get; } = new();

        public FocusSnapshot ReadFocus() =>
            new(
                Field is not null,
                Field?.Addon,
                false,
                true,
                Field?.AddonInstance ?? 0,
                Field?.NodePath ?? "",
                ImeEnabled: Field is not null,
                MaxLine: Field == Fields.MarketSearch ? 1u : 0,
                MaxByte: Field == Fields.MacroName ? 60u : 0
            );

        public bool Composes(TextFieldGroup group) => !Off.Contains(group);

        public void ObserveFocus(TextFieldId? field) => ObservedFocus.Add(field);

        public void SetForwarding(bool? value) => Toggles.Add(value);

        public void Write(TextFieldId field, UserText text)
        {
            WrittenTo.Add(field);
            Written.Add(text.Reveal());
        }
    }

    private void Activate()
    {
        host.Session!.Forwarding = true;
        host.Session.ObserveFocus(Fields.ChatBox);
    }

    [Fact]
    public void A_waited_key_reply_is_settled_before_the_next_message_the_snapshot_taken_and_a_commit_written()
    {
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

        var (decision, _) = driver.OnKey(Down(0x41, 0x1E));
        Assert.IsType<GateDecision.Keyboard.Unasked>(decision);
        Assert.Empty(host.Written);
        Assert.True(host.Session!.Composition.Preedit.IsEmpty);

        driver.Tick();

        Assert.Equal(["か"], host.Written);
    }

    [Fact]
    public void The_tick_feeds_focus_to_the_host_and_session_and_writes_a_commit_that_arrived_out_of_band()
    {
        Activate();
        host.ChatBoxFocused = false;
        Fcitx.RaiseCommit("あ");

        driver.Tick();
        host.ChatBoxFocused = true;
        driver.Tick();

        Assert.Equal([null, Fields.ChatBox], host.ObservedFocus);
        Assert.Equal(Fields.ChatBox, host.Session!.FocusedField);
        Assert.Equal(["あ"], host.Written);
    }

    [Fact]
    public void The_tick_with_no_session_still_tells_the_host_the_focus()
    {
        host.Session = null;

        driver.Tick();

        Assert.Equal([Fields.ChatBox], host.ObservedFocus);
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
        Fcitx.Compose("か");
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
        Assert.True(driver.FrameComposition!.Preedit.IsEmpty);

        host.Session!.TakeSnapshot();
        Assert.False(driver.FrameComposition!.Preedit.IsEmpty);

        host.Session.ObserveFocus(null);
        Assert.Null(driver.FrameComposition);
    }

    [Fact]
    public void A_commit_is_written_to_the_field_it_was_composed_in()
    {
        host.Field = Fields.MarketSearch;
        driver.Tick();
        Fcitx.RaiseCommit("検索");

        driver.Tick();

        Assert.Equal([Fields.MarketSearch], host.WrittenTo);
        Assert.Equal(["検索"], host.Written);
    }

    [Fact]
    public void Moving_to_another_field_mid_composition_never_writes_the_commit_into_the_new_field()
    {
        host.Session!.Forwarding = true;
        host.Field = Fields.MarketSearch;
        driver.Tick();
        Fcitx.Compose("か");
        Fcitx.RaiseCommit("かき");

        host.Field = Fields.MacroName;
        driver.Tick();

        Assert.Empty(host.Written);
        Assert.Equal(Fields.MacroName, host.Session.FocusedField);
        Assert.Contains("Reset", Fcitx.Calls);
    }

    [Fact]
    public void A_commit_that_arrives_after_the_move_is_dropped_too()
    {
        host.Field = Fields.MarketSearch;
        driver.Tick();
        host.Field = null;
        driver.Tick();

        Fcitx.RaiseCommit("遅い");
        driver.Tick();

        Assert.Empty(host.Written);
    }

    [Fact]
    public void Keys_in_another_text_field_reach_the_gate_with_that_field()
    {
        host.Session!.Forwarding = true;
        host.Field = Fields.MarketSearch;
        Fcitx.Handled = true;

        var (decision, focus) = driver.OnKey(Down(0x4A, ScJ));

        Assert.Equal((GateVerdict.Swallow, KeyboardRule.Provisional), (decision.Verdict, decision.Rule));
        Assert.Equal(Fields.MarketSearch, focus.Field);
        Assert.Equal(Fields.MarketSearch, host.Session.FocusedField);
    }

    [Fact]
    public void A_field_with_the_ime_flag_on_takes_keys_composes_and_receives_its_commit()
    {
        host.Session!.Forwarding = true;
        host.Field = Fields.MarketSearch;
        Fcitx.Handled = true;

        driver.OnKey(Down(0x4A, ScJ));
        var (typed, _) = driver.OnKey(Char('j', ScJ));
        Fcitx.Compose("じ");
        Fcitx.RaiseCommit("じ");
        driver.Tick();

        Assert.Equal((GateVerdict.Swallow, KeyboardRule.Answered), (typed.Verdict, typed.Rule));
        Assert.Single(Fcitx.Asked);
        Assert.Equal([Fields.MarketSearch], host.WrittenTo);
        Assert.Equal(["じ"], host.Written);
    }

    [Fact]
    public void A_commit_arriving_while_another_field_is_focused_is_not_written_to_it()
    {
        host.Field = Fields.MarketSearch;
        driver.Tick();
        var pending = new TaskCompletionSource();
        Fcitx.FocusInReply = pending;

        host.Field = Fields.MacroName;
        driver.Tick();
        Fcitx.RaiseCommit("検索語");
        driver.Tick();

        Assert.Empty(host.Written);
    }

    [Fact]
    public void A_commit_from_another_field_arriving_while_the_chat_box_is_focused_is_not_written_to_it()
    {
        host.Field = Fields.MarketSearch;
        driver.Tick();
        Fcitx.FocusInReply = new TaskCompletionSource();

        host.Field = Fields.ChatBox;
        driver.Tick();
        Fcitx.RaiseCommit("検索語");
        driver.Tick();

        Assert.Empty(host.Written);
    }

    // FFIB-59's plan: a field whose group is off acts as no field. The group each field belongs to is FocusSnapshotTests' fact.
    public static TheoryData<bool> EitherGroup => new(true, false);

    private static (TextFieldId Off, TextFieldId On, TextFieldGroup Group) OneGroupOff(bool game) =>
        game ? (Fields.MarketSearch, Fields.MacroName, TextFieldGroup.Game) : (Fields.MacroName, Fields.MarketSearch, TextFieldGroup.Player);

    [Theory]
    [MemberData(nameof(EitherGroup))]
    public void In_a_field_whose_group_is_off_a_key_and_the_toggle_key_pass_and_fcitx_is_never_focused_in(bool game)
    {
        var (off, _, group) = OneGroupOff(game);
        host.Session!.Forwarding = true;
        host.Off.Add(group);
        host.Field = off;
        Fcitx.Handled = true;

        driver.Tick();
        var (typed, focus) = driver.OnKey(Down(VkJ, ScJ));
        var (character, _) = driver.OnKey(Char('j', ScJ));
        keyState.Modifiers = new Modifiers { Alt = true };
        var (toggle, _) = driver.OnKey(SysDown(VkOem5, ScSection));

        Assert.Equal([GateVerdict.Pass, GateVerdict.Pass, GateVerdict.Pass], [typed.Verdict, character.Verdict, toggle.Verdict]);
        Assert.Empty(host.Toggles);
        Assert.Empty(Fcitx.Asked);
        Assert.DoesNotContain("FocusIn", Fcitx.Calls);
        Assert.Equal([null], host.ObservedFocus);
        Assert.Equal(off, focus.Field);
    }

    [Theory]
    [MemberData(nameof(EitherGroup))]
    public void With_one_group_off_the_other_group_and_the_chat_box_still_compose(bool game)
    {
        var (_, on, group) = OneGroupOff(game);
        host.Session!.Forwarding = true;
        host.Off.Add(group);

        foreach (var field in new[] { on, Fields.ChatBox })
        {
            host.Field = field;
            driver.Tick();
            Fcitx.RaiseCommit("字");
            driver.Tick();
        }

        Assert.Equal([on, Fields.ChatBox], host.WrittenTo);
    }

    [Theory]
    [MemberData(nameof(EitherGroup))]
    public void Turning_a_group_off_mid_composition_cancels_it_and_drops_a_late_commit(bool game)
    {
        var (field, _, group) = OneGroupOff(game);
        host.Session!.Forwarding = true;
        host.Field = field;
        driver.Tick();
        Fcitx.Compose("か");

        host.Off.Add(group);
        driver.Tick();
        Fcitx.RaiseCommit("遅い");
        driver.Tick();

        Assert.Contains("Reset", Fcitx.Calls);
        Assert.Null(host.Session.FocusedField);
        Assert.Empty(host.Written);
    }
}
