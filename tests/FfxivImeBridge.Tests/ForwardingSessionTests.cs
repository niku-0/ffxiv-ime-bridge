using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Fcitx.Testing;
using FfxivImeBridge.Session;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class ForwardingSessionTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(20);
    private static readonly KeyEvent K = KeyEvents.Char('k');

    private readonly FakeFcitx fcitx = new();
    private readonly List<string> chat = new();
    private readonly ForwardingSession session;
    private FakeInputContext Context => fcitx.Created[^1];

    public ForwardingSessionTests()
    {
        session = Open();
    }

    private ForwardingSession Open() => ForwardingSession.OpenAsync(fcitx, chat.Add, _ => { }, askTimeout: ShortTimeout).GetAwaiter().GetResult();

    private static Task<bool> Silence() => new TaskCompletionSource<bool>().Task;

    private void AskUnanswered(int count, ForwardingSession? on = null)
    {
        for (var i = 0; i < count; i++)
        {
            Context.Replies.Enqueue(Silence());
            Assert.IsType<KeyAnswer.TimedOut>((on ?? session).Ask(K));
        }
    }

    [Fact]
    public void Three_consecutive_unanswered_asks_degrade_forwarding()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);

        AskUnanswered(2);
        Assert.False(session.Degraded);
        AskUnanswered(1);
        Assert.True(session.Degraded);
        Assert.False(session.GateActive);
        Assert.Equal(["IME Bridge: forwarding on", "IME Bridge: fcitx5 is not answering, forwarding degraded"], chat);
    }

    [Fact]
    public void An_answer_resets_the_timeout_count()
    {
        AskUnanswered(2);
        Context.Replies.Enqueue(Task.FromResult(true));
        Assert.IsType<KeyAnswer.Consumed>(session.Ask(K));
        AskUnanswered(2);
        Assert.False(session.Degraded);
    }

    [Fact]
    public void A_faulted_call_counts_as_no_answer()
    {
        for (var i = 0; i < 3; i++)
        {
            Context.Replies.Enqueue(Task.FromException<bool>(new IOException("connection closed")));
            Assert.IsType<KeyAnswer.TimedOut>(session.Ask(K));
        }
        Assert.True(session.Degraded);
    }

    [Fact]
    public void An_answer_says_whether_fcitx5_took_the_key_and_how_long_it_took()
    {
        Context.Replies.Enqueue(Task.FromResult(true));
        Context.Replies.Enqueue(Task.FromResult(false));

        var consumed = session.Ask(K);
        Assert.IsType<KeyAnswer.Consumed>(consumed);
        Assert.IsType<KeyAnswer.Declined>(session.Ask(K));
        Assert.Equal(2, Context.Asked.Count);
    }

    public static TheoryData<bool> FcitxGone => new() { false, true };

    private void LoseFcitx(bool connectionDies)
    {
        if (connectionDies)
            fcitx.Die("socket closed");
        else
            fcitx.Leave();
        session.Tick();
        Assert.True(session.Degraded);
    }

    [Theory]
    [MemberData(nameof(FcitxGone))]
    public void With_nothing_to_talk_to_ask_makes_no_call_and_declines_without_a_wait(bool connectionDies)
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        LoseFcitx(connectionDies);

        for (var i = 0; i < 3; i++)
            Assert.Equal(new KeyAnswer.NotAsked(), session.Ask(K));
        Assert.Empty(Context.Asked);
    }

    [Theory]
    [MemberData(nameof(FcitxGone))]
    public void With_nothing_to_talk_to_tell_select_and_paging_reach_no_context(bool connectionDies)
    {
        session.ObserveFocus(Fields.ChatBox);
        LoseFcitx(connectionDies);
        Context.Calls.Clear();

        session.Tell(K);
        session.Tell(K.AsRelease());
        session.SelectCandidate(1);
        session.NextPage();
        session.PreviousPage();
        Assert.Empty(Context.Sent);
        Assert.Empty(Context.Calls);
    }

    [Fact]
    public void Tell_select_and_paging_reach_the_context_while_fcitx5_is_there()
    {
        session.Tell(K);
        session.SelectCandidate(1);
        session.NextPage();
        session.PreviousPage();
        Assert.Equal([K], Context.Sent);
        Assert.Equal(["SelectCandidate 1", "NextPage", "PrevPage"], Context.Calls);
    }

    [Fact]
    public void The_timeout_count_does_not_carry_from_one_session_to_the_next()
    {
        AskUnanswered(2);
        var next = Open();
        AskUnanswered(1, next);
        Assert.False(next.Degraded);
    }

    [Fact]
    public void The_timeout_count_restarts_after_degraded_by_timeouts_lifts()
    {
        session.ObserveFocus(Fields.ChatBox);
        AskUnanswered(3);
        Assert.True(session.Degraded);
        session.ObserveFocus(null);
        session.ObserveFocus(Fields.ChatBox);
        Assert.False(session.Degraded);

        AskUnanswered(1);
        Assert.False(session.Degraded);
    }

    [Fact]
    public void Chat_box_focus_gained_focuses_the_context_and_focus_lost_resets_then_unfocuses()
    {
        session.ObserveFocus(Fields.ChatBox);
        Assert.Equal(["FocusIn"], Context.Calls);

        session.ObserveFocus(null);
        Assert.Equal(["FocusIn", "Reset", "FocusOut"], Context.Calls);
    }

    [Fact]
    public void The_game_window_going_inactive_with_the_box_focused_is_a_focus_loss_and_coming_back_a_gain()
    {
        static FocusSnapshot Snapshot(bool boxFocused, bool windowActive) =>
            new(TextInputActive: boxFocused, OwnerAddon: "ChatLog", UiHidden: false, WindowActive: windowActive);

        session.ObserveFocus(Snapshot(boxFocused: true, windowActive: true).Field);
        session.ObserveFocus(Snapshot(boxFocused: true, windowActive: false).Field);
        Assert.Equal(["FocusIn", "Reset", "FocusOut"], Context.Calls);

        session.ObserveFocus(Snapshot(boxFocused: true, windowActive: true).Field);
        Assert.Equal(["FocusIn", "Reset", "FocusOut", "FocusIn"], Context.Calls);

        session.ObserveFocus(Snapshot(boxFocused: false, windowActive: true).Field);
        Assert.Equal(["FocusIn", "Reset", "FocusOut", "FocusIn", "Reset", "FocusOut"], Context.Calls);
        Context.Calls.Clear();
        session.ObserveFocus(Snapshot(boxFocused: false, windowActive: false).Field);
        session.ObserveFocus(Snapshot(boxFocused: false, windowActive: true).Field);
        Assert.Empty(Context.Calls);
    }

    [Fact]
    public void Only_the_first_reader_to_see_an_edge_issues_the_call()
    {
        session.ObserveFocus(Fields.ChatBox);
        session.ObserveFocus(Fields.ChatBox);
        session.ObserveFocus(Fields.ChatBox);
        Assert.Equal(["FocusIn"], Context.Calls);
    }

    [Fact]
    public void Focus_is_tracked_whether_or_not_forwarding_is_on()
    {
        Assert.False(session.Forwarding);
        session.ObserveFocus(Fields.ChatBox);
        Assert.Equal(["FocusIn"], Context.Calls);
    }

    [Fact]
    public void Flipping_forwarding_prints_one_chat_line_per_change()
    {
        session.Forwarding = true;
        session.Forwarding = true;
        session.Forwarding = false;
        Assert.Equal(["IME Bridge: forwarding on", "IME Bridge: forwarding off"], chat);
    }

    [Fact]
    public void The_input_method_reported_on_the_reader_thread_is_visible_after_the_next_tick()
    {
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseInputMethod("keyboard-us-intl");
        Assert.Null(session.CurrentInputMethod);

        session.Tick();
        Assert.Equal("keyboard-us-intl", session.CurrentInputMethod?.UniqueName);
    }

    [Theory]
    [InlineData("mozc", "あ")]
    [InlineData("keyboard-us-intl", "A")]
    [InlineData("keyboard-us", "A")]
    [InlineData("anthy", "A")]
    [InlineData("pinyin", "P")]
    public void The_indicator_glyph_names_the_contexts_input_method(string uniqueName, string glyph)
    {
        session.Forwarding = true;
        Context.RaiseInputMethod(uniqueName);
        session.Tick();
        Assert.Equal(glyph, session.IndicatorGlyph.Text);
    }

    [Theory]
    [InlineData("mozc", true)]
    [InlineData("keyboard-us", false)]
    [InlineData("pinyin", false)]
    public void Only_mozc_is_shown_as_hiragana(string uniqueName, bool hiragana)
    {
        session.Forwarding = true;
        Context.RaiseInputMethod(uniqueName);
        session.Tick();
        Assert.Equal(hiragana, session.IndicatorGlyph.State == IndicatorState.Hiragana);
    }

    [Theory]
    [InlineData("fcitx_mozc_hiragana", "あ", true)]
    [InlineData("fcitx_mozc_direct", "A", false)]
    [InlineData("fcitx_mozc_katakana_full", "ア", false)]
    [InlineData("fcitx_mozc_alpha_half", "半", false)]
    [InlineData("fcitx_mozc_alpha_full", "全", false)]
    [InlineData("fcitx_mozc_katakana_half", "ｱ", false)]
    [InlineData(null, "あ", true)]
    [InlineData("input-keyboard", "あ", true)]
    public void Mozcs_glyph_follows_its_mode_by_the_tray_icon(string? trayIcon, string text, bool hiragana)
    {
        var state = hiragana ? IndicatorState.Hiragana : IndicatorState.Letter;
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseInputMethod("mozc");
        fcitx.ChangeTrayIcon(trayIcon);
        session.Tick();
        Assert.Equal(new IndicatorGlyph(state, text), session.IndicatorGlyph);
    }

    [Fact]
    public void Hankaku_zenkaku_there_and_back_turns_the_glyph_to_A_and_back_to_hiragana()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseInputMethod("mozc");
        fcitx.ChangeTrayIcon("fcitx_mozc_hiragana");
        session.Tick();
        Assert.Equal("あ", session.IndicatorGlyph.Text);

        fcitx.ChangeTrayIcon("fcitx_mozc_direct");
        session.Tick();
        Assert.Equal("A", session.IndicatorGlyph.Text);

        fcitx.ChangeTrayIcon("fcitx_mozc_hiragana");
        session.Tick();
        Assert.Equal("あ", session.IndicatorGlyph.Text);
    }

    [Fact]
    public void A_keyboard_layout_stays_A_whatever_the_tray_icon_says()
    {
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseInputMethod("keyboard-us");
        fcitx.ChangeTrayIcon("fcitx_mozc_hiragana");
        session.Tick();
        Assert.Equal(new IndicatorGlyph(IndicatorState.Letter, "A"), session.IndicatorGlyph);
    }

    [Fact]
    public void The_tray_icon_is_read_on_focus_gain()
    {
        fcitx.TrayIcon = "fcitx_mozc_direct";
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.Equal("fcitx_mozc_direct", session.TrayIcon);
    }

    [Fact]
    public void A_tray_icon_change_while_the_chat_box_is_unfocused_belongs_to_another_program_and_is_not_read()
    {
        session.ObserveFocus(Fields.ChatBox);
        fcitx.ChangeTrayIcon("fcitx_mozc_direct");
        session.Tick();
        session.ObserveFocus(null);

        fcitx.ChangeTrayIcon("fcitx_mozc_hiragana");
        session.Tick();
        Assert.Equal("fcitx_mozc_direct", session.TrayIcon);
    }

    [Fact]
    public void A_read_answered_after_focus_loss_is_dropped()
    {
        var pending = new TaskCompletionSource<string?>();
        fcitx.TrayIconReplies.Enqueue(pending.Task);
        session.ObserveFocus(Fields.ChatBox);
        session.ObserveFocus(null);

        pending.SetResult("fcitx_mozc_direct");
        session.Tick();
        Assert.Null(session.TrayIcon);
    }

    [Fact]
    public void A_slow_read_does_not_overwrite_a_later_one()
    {
        var slow = new TaskCompletionSource<string?>();
        fcitx.TrayIconReplies.Enqueue(slow.Task);
        session.ObserveFocus(Fields.ChatBox);
        fcitx.ChangeTrayIcon("fcitx_mozc_hiragana");
        session.Tick();

        slow.SetResult("fcitx_mozc_direct");
        session.Tick();
        Assert.Equal("fcitx_mozc_hiragana", session.TrayIcon);
    }

    [Fact]
    public void Nothing_reads_the_tray_icon_while_fcitx5_is_off_the_bus()
    {
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        fcitx.Leave();
        session.Tick();
        fcitx.TrayIconReplies.Enqueue(Task.FromResult<string?>("fcitx_mozc_direct"));

        fcitx.ChangeTrayIcon("fcitx_mozc_direct");
        session.Tick();
        Assert.Single(fcitx.TrayIconReplies);
    }

    [Fact]
    public void Forwarding_on_before_any_field_had_focus_already_shows_the_keyboard_layout_glyph()
    {
        session.Forwarding = true;
        session.Tick();
        Assert.Null(session.FocusedField);
        Assert.Equal(new IndicatorGlyph(IndicatorState.Letter, "A"), session.IndicatorGlyph);
    }

    [Fact]
    public void The_glyph_stays_on_the_last_mode_after_every_field_loses_focus()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.MarketSearch);
        Context.RaiseInputMethod("mozc");
        fcitx.ChangeTrayIcon("fcitx_mozc_katakana_full");
        session.Tick();

        session.ObserveFocus(null);
        session.Tick();

        Assert.Equal(new IndicatorGlyph(IndicatorState.Letter, "ア"), session.IndicatorGlyph);
    }

    [Fact]
    public void The_composition_snapshot_moves_only_when_taken_on_the_game_thread()
    {
        Context.Compose("か");
        Assert.True(session.IsComposing);
        Assert.False(session.Composition.IsComposing);

        session.TakeSnapshot();
        Assert.Equal("か", session.Composition.Preedit.Text);

        Context.StopComposing();
        session.Tick();
        Assert.False(session.Composition.IsComposing);
    }

    [Fact]
    public void Committed_text_waits_in_the_commit_queue_for_the_native_write()
    {
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseCommit("か");
        Context.RaiseCommit("き");
        Assert.True(session.TryTakeCommit(out var first));
        Assert.Equal("か", first.Text.Reveal());
        Assert.True(session.TryTakeCommit(out var second));
        Assert.Equal("き", second.Text.Reveal());
        Assert.False(session.TryTakeCommit(out _));
    }

    [Fact]
    public void Fcitx5_leaving_the_bus_degrades_forwarding_with_one_chat_line_and_the_gate_stops_acting()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        Context.RaiseInputMethod("mozc");
        session.Tick();
        Assert.True(session.GateActive);

        fcitx.Leave();
        Assert.False(session.Degraded);
        session.Tick();
        Assert.True(session.Degraded);
        Assert.True(session.Forwarding);
        Assert.False(session.GateActive);
        Assert.Equal(new IndicatorGlyph(IndicatorState.Degraded, "!"), session.IndicatorGlyph);
        Assert.Equal(["IME Bridge: forwarding on", "IME Bridge: fcitx5 left the bus, forwarding degraded"], chat);

        fcitx.Leave();
        session.Tick();
        Assert.Equal(2, chat.Count);
    }

    [Fact]
    public void After_bus_loss_the_next_focus_gain_with_fcitx5_back_recreates_the_context_and_lifts_degraded()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        var old = Context;
        fcitx.Leave();
        session.Tick();

        session.ObserveFocus(null);
        Assert.Equal(["FocusIn"], old.Calls);

        fcitx.Return();
        session.Tick();
        Assert.True(session.Degraded);
        Assert.Single(fcitx.Created);

        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.False(session.Degraded);
        Assert.Equal(2, fcitx.Created.Count);
        Assert.True(old.Disposed);
        Assert.Equal(["FocusIn"], Context.Calls);
        Assert.Null(session.CurrentInputMethod);
        Assert.True(session.GateActive);
    }

    [Fact]
    public void A_focus_gain_while_fcitx5_is_still_gone_keeps_degraded_and_creates_nothing()
    {
        session.ObserveFocus(Fields.ChatBox);
        fcitx.Leave();
        session.Tick();
        session.ObserveFocus(null);

        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.True(session.Degraded);
        Assert.Single(fcitx.Created);
    }

    [Fact]
    public void Recreation_finishes_on_a_later_tick_and_focuses_only_if_the_chat_box_is_still_focused()
    {
        session.ObserveFocus(Fields.ChatBox);
        fcitx.Leave();
        session.Tick();
        session.ObserveFocus(null);
        fcitx.Return();
        session.Tick();

        var pending = new TaskCompletionSource<IInputContextClient>();
        fcitx.PendingCreation = pending;
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.True(session.Degraded);

        session.ObserveFocus(null);
        var replacement = new FakeInputContext();
        pending.SetResult(replacement);
        session.Tick();
        Assert.False(session.Degraded);
        Assert.Empty(replacement.Calls);

        session.ObserveFocus(Fields.ChatBox);
        Assert.Equal(["FocusIn"], replacement.Calls);
    }

    [Fact]
    public void A_failed_recreation_stays_degraded_and_is_retried_on_the_next_focus_gain()
    {
        session.ObserveFocus(Fields.ChatBox);
        fcitx.Leave();
        session.Tick();
        session.ObserveFocus(null);
        fcitx.Return();
        session.Tick();

        var pending = new TaskCompletionSource<IInputContextClient>();
        fcitx.PendingCreation = pending;
        session.ObserveFocus(Fields.ChatBox);
        pending.SetException(new InvalidOperationException("no reply"));
        session.Tick();
        Assert.True(session.Degraded);

        session.ObserveFocus(null);
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.False(session.Degraded);
        Assert.Equal(["FocusIn"], Context.Calls);
    }

    [Fact]
    public void Degraded_by_timeouts_lifts_on_the_next_focus_gain_without_recreating_the_context()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        AskUnanswered(3);
        Assert.True(session.Degraded);
        Assert.False(session.GateActive);
        Assert.Equal(["IME Bridge: forwarding on", "IME Bridge: fcitx5 is not answering, forwarding degraded"], chat);

        session.ObserveFocus(null);
        session.ObserveFocus(Fields.ChatBox);
        Assert.False(session.Degraded);
        Assert.Single(fcitx.Created);
        Assert.Equal(["FocusIn", "Reset", "FocusOut", "FocusIn"], Context.Calls);
    }

    [Fact]
    public void Bus_loss_on_top_of_timeouts_still_needs_the_context_recreated()
    {
        session.ObserveFocus(Fields.ChatBox);
        AskUnanswered(3);
        fcitx.Leave();
        session.Tick();
        Assert.Single(chat);
        fcitx.Return();
        session.Tick();
        session.ObserveFocus(null);
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.Equal(2, fcitx.Created.Count);
    }

    [Fact]
    public async Task Disposing_cancels_unfocuses_and_destroys_the_context()
    {
        session.ObserveFocus(Fields.ChatBox);
        await session.DisposeAsync();
        Assert.Equal(["FocusIn", "Reset", "FocusOut", "Dispose"], Context.Calls);
    }

    [Fact]
    public async Task Disposing_after_fcitx5_left_the_bus_lets_the_context_go_without_destroying_it()
    {
        session.ObserveFocus(Fields.ChatBox);
        var old = Context;
        fcitx.Leave();
        session.Tick();

        await session.DisposeAsync();

        Assert.Equal(["FocusIn", "Abandon"], old.Calls);
        Assert.False(old.Disposed);
        Assert.True(old.Abandoned);
    }

    [Fact]
    public async Task Disposing_after_the_connection_died_lets_the_context_go_without_destroying_it()
    {
        session.ObserveFocus(Fields.ChatBox);
        var old = Context;
        fcitx.Die("socket closed");
        session.Tick();

        await session.DisposeAsync();

        Assert.Equal(["FocusIn", "Abandon"], old.Calls);
        Assert.False(old.Disposed);
        Assert.True(old.Abandoned);
    }

    [Fact]
    public void A_late_signal_from_the_replaced_context_is_ignored()
    {
        session.ObserveFocus(Fields.ChatBox);
        var old = Context;
        fcitx.Leave();
        session.Tick();
        session.ObserveFocus(null);
        fcitx.Return();
        session.Tick();
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.NotSame(old, Context);

        old.RaiseInputMethod("mozc");
        old.RaiseCommit("stale");
        session.Tick();
        Assert.Null(session.CurrentInputMethod);
        Assert.False(session.TryTakeCommit(out _));
    }

    [Fact]
    public void The_connection_dying_degrades_forwarding_with_one_chat_line_and_nothing_is_recreated()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Context.Calls.Clear();

        fcitx.Die("socket closed");
        session.Tick();
        Assert.True(session.Degraded);
        Assert.True(session.ConnectionLost);
        Assert.True(session.Forwarding);
        Assert.False(session.GateActive);
        Assert.Equal(new IndicatorGlyph(IndicatorState.Degraded, "!"), session.IndicatorGlyph);
        Assert.Equal(["IME Bridge: forwarding on", "IME Bridge: lost the connection to fcitx5, forwarding degraded"], chat);

        session.ObserveFocus(null);
        fcitx.Return();
        session.Tick();
        session.ObserveFocus(Fields.ChatBox);
        session.Tick();
        Assert.Empty(Context.Calls);
        Assert.Single(fcitx.Created);
        Assert.True(session.ConnectionLost);
    }

    [Fact]
    public void The_connection_dying_on_top_of_bus_loss_or_timeouts_becomes_connection_lost_silently()
    {
        session.Forwarding = true;
        fcitx.Leave();
        session.Tick();
        Assert.Equal(2, chat.Count);

        fcitx.Die("socket closed");
        session.Tick();
        Assert.True(session.ConnectionLost);
        Assert.Equal(2, chat.Count);

        fcitx.Leave();
        session.Tick();
        Assert.True(session.ConnectionLost);
        Assert.Equal(2, chat.Count);
    }

    [Fact]
    public async Task The_session_opens_with_the_forwarding_it_is_given_without_a_chat_line()
    {
        var on = await ForwardingSession.OpenAsync(fcitx, chat.Add, _ => { }, forwarding: true);
        Assert.True(on.Forwarding);
        Assert.Equal([], chat);
    }

    private (ForwardingSession Session, FakeInputContext Context, List<string> Log) OpenLogged()
    {
        var log = new List<string>();
        var opened = ForwardingSession.OpenAsync(fcitx, chat.Add, log.Add, askTimeout: ShortTimeout).GetAwaiter().GetResult();
        return (opened, fcitx.Created[^1], log);
    }

    [Fact]
    public void Moving_straight_to_another_field_resets_the_composition_and_focuses_the_context_again()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.MarketSearch);
        Context.Compose("か");
        session.TakeSnapshot();
        Assert.True(session.IsComposing);

        session.ObserveFocus(Fields.MacroName);

        Assert.Equal(["FocusIn", "Reset", "FocusOut", "FocusIn"], Context.Calls);
        Assert.Equal(Fields.MacroName, session.FocusedField);
    }

    [Fact]
    public void Two_fields_that_differ_only_in_their_enclosing_node_are_told_apart_by_a_move()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.Answer1);

        session.ObserveFocus(Fields.Answer2);

        Assert.Equal(["FocusIn", "Reset", "FocusOut", "FocusIn"], Context.Calls);
    }

    [Fact]
    public void A_commit_from_the_old_field_arriving_before_fcitx5_answers_the_new_focus_is_not_taken_for_the_new_fields()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.MarketSearch);
        var answer = new TaskCompletionSource();
        context.FocusInReply = answer;

        live.ObserveFocus(Fields.MacroName);
        context.RaiseCommit("遅い");
        answer.SetResult();

        Assert.False(live.TryTakeCommit(out _));
        context.RaiseCommit("新しい");
        Assert.True(live.TryTakeCommit(out var commit));
        Assert.Equal(Fields.MacroName, commit.Field);
    }

    [Fact]
    public void A_commit_from_another_field_arriving_before_the_move_to_the_chat_box_is_answered_is_not_written_to_the_chat_box()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.MarketSearch);
        context.FocusInReply = new TaskCompletionSource();

        live.ObserveFocus(Fields.ChatBox);
        context.RaiseCommit("検索語");

        Assert.False(live.TryTakeCommit(out _));
    }

    [Fact]
    public void A_late_chat_box_commit_after_a_move_to_another_field_still_goes_to_the_chat_box()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.ChatBox);
        context.FocusInReply = new TaskCompletionSource();

        live.ObserveFocus(Fields.MarketSearch);
        context.RaiseCommit("こんにちは");

        Assert.True(live.TryTakeCommit(out var commit));
        Assert.Equal(Fields.ChatBox, commit.Field);
    }

    [Fact]
    public void A_commit_still_queued_when_focus_moves_to_another_field_is_dropped_without_its_text_in_the_log()
    {
        var (live, context, log) = OpenLogged();
        live.ObserveFocus(Fields.MarketSearch);
        context.RaiseCommit("秘密の検索");

        live.ObserveFocus(Fields.MacroName);

        Assert.False(live.TryTakeCommit(out _));
        Assert.Contains(log, line => line.Contains("dropped a Commit"));
        Assert.DoesNotContain(log, line => line.Contains("秘密"));
    }

    [Fact]
    public void A_commit_that_arrives_after_the_field_lost_focus_is_dropped()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.MarketSearch);
        live.ObserveFocus(null);

        context.RaiseCommit("遅い");

        Assert.False(live.TryTakeCommit(out _));
    }

    [Fact]
    public void A_commit_from_a_field_is_delivered_with_that_fields_identity_while_it_keeps_focus()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.MarketSearch);

        context.RaiseCommit("検索");

        Assert.True(live.TryTakeCommit(out var commit));
        Assert.Equal(Fields.MarketSearch, commit.Field);
        Assert.Equal("検索", commit.Text.Reveal());
    }

    [Fact]
    public void A_chat_box_commit_is_still_delivered_after_the_box_lost_focus_because_the_game_lets_it_be_addressed_by_name()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.ChatBox);
        live.ObserveFocus(null);

        context.RaiseCommit("こんにちは");

        Assert.True(live.TryTakeCommit(out var commit));
        Assert.Equal(Fields.ChatBox, commit.Field);
    }

    [Fact]
    public void Forwarding_is_one_switch_whatever_field_has_focus()
    {
        session.Forwarding = true;
        session.ObserveFocus(Fields.MarketSearch);
        Assert.True(session.GateActive);
        session.ObserveFocus(Fields.ChatBox);
        Assert.True(session.GateActive);
    }

    [Fact]
    public void A_commit_from_a_field_left_before_fcitx5_answered_its_focus_is_not_written_to_the_chat_box_the_player_returned_to()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.ChatBox);
        var searchAnswer = new TaskCompletionSource();
        context.FocusInReply = searchAnswer;
        live.ObserveFocus(Fields.MarketSearch);
        var chatAnswer = new TaskCompletionSource();
        context.FocusInReply = chatAnswer;
        live.ObserveFocus(Fields.ChatBox);

        searchAnswer.SetResult();
        context.RaiseCommit("検索語");

        Assert.False(live.TryTakeCommit(out _));
    }

    [Fact]
    public void A_commit_from_a_field_left_before_fcitx5_answered_its_focus_is_not_written_to_the_chat_box_when_no_field_is_focused()
    {
        var (live, context, _) = OpenLogged();
        live.ObserveFocus(Fields.ChatBox);
        var searchAnswer = new TaskCompletionSource();
        context.FocusInReply = searchAnswer;
        live.ObserveFocus(Fields.MarketSearch);
        live.ObserveFocus(null);

        searchAnswer.SetResult();
        context.RaiseCommit("検索語");

        Assert.False(live.TryTakeCommit(out _));
    }
}
