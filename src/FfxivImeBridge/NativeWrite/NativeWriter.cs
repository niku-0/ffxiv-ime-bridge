using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// One Native Write's outcome, for the log and the Chat Box debug tab:
/// <see cref="Written"/>, <see cref="Refused"/> or <see cref="Failed"/>, each
/// holding the plan it has, if any. Closed: <see cref="Match{T}"/> has one
/// function per case.
/// </summary>
internal abstract record WriteReport
{
    private WriteReport(UserText text, string detail)
    {
        At = DateTime.Now;
        Text = text;
        Detail = detail;
    }

    public DateTime At { get; }

    /// <summary>What fcitx5 sent.</summary>
    public UserText Text { get; }

    public string Detail { get; }

    /// <summary>The outcome as the log words it.</summary>
    public abstract string Outcome { get; }

    /// <summary>The plan the write followed or was refused on; null when it never got that far.</summary>
    public abstract SplicePlan? Plan { get; }

    public abstract T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed);

    /// <summary>The text is in the Chat Box with the Cursor after it.</summary>
    public sealed record Written : WriteReport
    {
        /// <summary>The text went in as planned; the detail says where, in the Chat Box's own bytes.</summary>
        public Written(UserText text, SplicePlan.Placed plan)
            : base(text, Where(plan)) => PlacedPlan = plan;

        public SplicePlan.Placed PlacedPlan { get; }

        private static string Where(SplicePlan.Placed plan) =>
            plan.Match(
                atCursor: at => $"InsertText at byte {at.CursorByteOffset.Value - Encoding.UTF8.GetByteCount(plan.Committed.Reveal())}",
                atGameCursor: at =>
                    $"InsertText at the game's cursor, index {at.CursorIndexAfter.Value - CursorIndex.CountCodePoints(Encoding.UTF8.GetBytes(plan.Committed.Reveal()))} (the box holds auto-translate entries)",
                appendedAtEnd: _ => "appended at the end with SetText (cursor unusable)"
            );

        public override string Outcome => nameof(Written);
        public override SplicePlan? Plan => PlacedPlan;

        public override T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed) => written(this);
    }

    /// <summary>Overflow: the text would not fit, nothing was written, the user was told.</summary>
    public sealed record Refused : WriteReport
    {
        /// <summary>Overflow: the plan says by how much, and nothing was written.</summary>
        public Refused(UserText text, SplicePlan.Overflow plan, ChatBoxLimits limits)
            : base(text, Overflow.Describe(plan, limits)) => OverflowPlan = plan;

        public SplicePlan.Overflow OverflowPlan { get; }
        public override string Outcome => nameof(Refused);
        public override SplicePlan? Plan => OverflowPlan;

        public override T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed) => refused(this);
    }

    /// <summary>The Chat Box was not there or the write threw; the text is only in the log.</summary>
    public sealed record Failed : WriteReport
    {
        /// <summary>Nothing was written: the Chat Box was not there, or the write threw.</summary>
        public Failed(UserText text, string detail)
            : base(text, detail) { }

        public override string Outcome => nameof(Failed);
        public override SplicePlan? Plan => null;

        public override T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed) => failed(this);
    }

    /// <summary>
    /// The committed text as it went in: what fcitx5 sent, minus the control
    /// characters the plan dropped. <see cref="Text"/> is what arrived, and the
    /// two differ only when <c>Plan.ControlsDropped</c> is set.
    /// </summary>
    public UserText Committed => Plan?.Committed ?? Text;

    /// <summary>
    /// What the log gets at Information: the outcome and the counts, without a
    /// character of what the user typed. <c>dalamud.log</c> is a file users
    /// upload to support channels.
    /// </summary>
    public string Summary
    {
        get
        {
            var text = Encoding.UTF8.GetBytes(Committed.Reveal());
            var sb = new StringBuilder($"{Outcome}: {Detail}; text {text.Length} bytes / {CursorIndex.CountCodePoints(text)} code points");
            if (Plan is { ControlsDropped: > 0 } plan)
                sb.Append($" ({Overflow.Count(plan.ControlsDropped, "control character")} dropped)");
            return sb.ToString();
        }
    }

    public sealed override string ToString()
    {
        var line = $"{At:HH:mm:ss.fff} \"{Text.Reveal()}\" {Outcome}: {Detail}";
        return Plan is not { } plan
            ? line
            : line
                + Environment.NewLine
                + "plan: "
                + plan.Match(
                    overflow: o => $"overflow controlsDropped={o.ControlsDropped} charsOver={o.CharsOver} bytesOver={o.BytesOver}",
                    atCursor: p =>
                        $"placement={nameof(SplicePlan.Placed.AtCursor)} cursorByteOffset={p.CursorByteOffset} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}",
                    atGameCursor: p =>
                        $"placement={nameof(SplicePlan.Placed.AtGameCursor)} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}",
                    appendedAtEnd: p =>
                        $"placement={nameof(SplicePlan.Placed.AppendedAtEnd)} cursorByteOffset={p.CursorByteOffset} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}"
                );
    }
}

/// <summary>
/// The Native Write: puts committed text into the Chat Box at the Cursor and
/// leaves the Cursor after it — read text and cursor, plan the splice, let the
/// game's own <c>InsertText</c> do it at its cursor with the cursor index already
/// written after the text, tell the component the selection moved so it draws
/// the cursor there. The game's splice, not <c>SetText</c>, is used because
/// only it refreshes the input module's copy of the text — the before/after
/// split its keystrokes edit at, which the game also hands back to the
/// component on focus loss (a <c>SetText</c> write would vanish on clicking out
/// of the box) — and the splice rebuilds that split from the cursor index, so
/// the index is written before it; in a box without auto-translate entries the
/// drawn cursor follows only the module's own <c>UpdateTextSelection</c>
/// notice. Overflow is refused before anything
/// is written, never truncated. Focus is not required: a Commit that lands
/// after the Chat Box lost focus is still the user's text and is written if the
/// box exists; only a missing box loses it, to the log. Nothing is ever sent
/// (ADR-0001). Main thread only: called from the message hook right after the
/// waited reply that produced the Commit, and from the framework tick for one
/// that arrived out of band.
/// </summary>
[GameEdge]
internal sealed class NativeWriter
{
    private readonly IGameGui gui;
    private readonly IPluginLog log;
    private readonly IChatGui chat;

    public NativeWriter(IGameGui gui, IPluginLog log, IChatGui chat)
    {
        this.gui = gui;
        this.log = log;
        this.chat = chat;
    }

    /// <summary>The last write's report, for the debug tab.</summary>
    public WriteReport? LastReport { get; private set; }
    public string? ReadError { get; private set; }

    /// <summary>The live state for the debug readout; null if the Chat Box is not there (or reading threw, see <see cref="ReadError"/>).</summary>
    public ChatBoxState? Read()
    {
        try
        {
            var state = ChatBoxAccess.Read(gui);
            ReadError = null;
            return state;
        }
        catch (Exception ex)
        {
            ReadError = ChatBoxAccess.Describe(ex);
            return null;
        }
    }

    /// <summary>Writes one Commit now. Never throws: the caller may be the game's message loop.</summary>
    public void Write(UserText text)
    {
        WriteReport report;
        try
        {
            report = Run(text);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Native Write: threw");
            report = new WriteReport.Failed(text, "threw: " + ChatBoxAccess.Describe(ex));
        }

        Publish(report);
    }

    private unsafe WriteReport Run(UserText text)
    {
        var input = ChatBoxAccess.Find(gui);
        if (input == null)
            return new WriteReport.Failed(text, "ChatLog addon or its text input not found");

        var box = ChatBoxAccess.ReadText(input);
        var handle = (nint)input; // a lambda cannot capture the pointer itself
        return ChatBoxSplice
            .Plan(box.RawText, box.CursorIndex, text, box.Limits)
            .Match(
                overflow: overflow => new WriteReport.Refused(text, overflow, box.Limits),
                atCursor: plan => InsertAtCursor((AtkComponentTextInput*)handle, text, plan, notifySelection: true),
                atGameCursor: plan => InsertAtCursor((AtkComponentTextInput*)handle, text, plan, notifySelection: false),
                appendedAtEnd: plan => SetAppended((AtkComponentTextInput*)handle, text, plan)
            );
    }

    private static unsafe WriteReport SetAppended(AtkComponentTextInput* input, UserText text, SplicePlan.Placed.AppendedAtEnd plan)
    {
        ChatBoxAccess.SetText(input, plan.Text); // the cursor cannot be trusted: write the whole planned text
        ChatBoxAccess.SetCursor(input, plan.CursorIndexAfter);
        return new WriteReport.Written(text, plan);
    }

    private static unsafe WriteReport InsertAtCursor(AtkComponentTextInput* input, UserText text, SplicePlan.Placed plan, bool notifySelection)
    {
        var expected = plan.CursorIndexAfter;
        // The game's splice lands at the module's before/after split, which is
        // where its next keystroke goes too, and rebuilds that split from
        // CursorPos once done — so the cursor goes in first, so that
        // the rebuilt split is after the text; the cursor write alone moves the
        // index and leaves the split, and the drawn cursor, where the splice began.
        ChatBoxAccess.SetCursor(input, expected);
        ChatBoxAccess.InsertText(input, plan.Committed.Reveal());
        // In a box without payloads the notice is what draws the cursor at the
        // index; in one holding an auto-translate entry the cursor is drawn
        // after the text without it. It hands the component the raw text as
        // its evaluated text too, which is right
        // only without payloads: with an auto-translate entry the two differ,
        // and the box is rebuilt from the evaluated one on the next focus-in
        // (v0.1.2:.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md).
        if (notifySelection)
            ChatBoxAccess.NotifySelection(input, expected);
        ChatBoxAccess.SetCursor(input, expected);
        return new WriteReport.Written(text, plan);
    }

    private void Publish(WriteReport report)
    {
        LastReport = report;
        // The lines on by default carry outcomes and counts; the ones that print
        // the draft are Debug and say so with Reveal().
        report.Match(
            written: written =>
            {
                log.Information("Native Write: {Summary}", written.Summary);
                log.Debug("Native Write: {Report}", written.ToString());
                return Unit.Value;
            },
            refused: refused =>
            {
                // Local client-side line, not a sent message (ADR-0001).
                chat.Print(Strings.Overflow(refused.Detail));
                log.Warning("Native Write: refused, {Detail}", refused.Detail);
                log.Debug("Native Write: refused text: {Text}", refused.Text.Reveal());
                return Unit.Value;
            },
            failed: failed =>
            {
                log.Warning(
                    "Native Write: failed, {Detail}; the committed text is lost ({Bytes} bytes)",
                    failed.Detail,
                    Encoding.UTF8.GetByteCount(failed.Text.Reveal())
                );
                log.Debug("Native Write: lost text: {Text}", failed.Text.Reveal());
                return Unit.Value;
            }
        );
    }
}
