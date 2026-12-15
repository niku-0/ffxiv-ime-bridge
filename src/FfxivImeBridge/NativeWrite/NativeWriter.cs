using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivImeBridge.NativeWrite;

internal abstract record WriteReport
{
    private WriteReport(TextFieldId field, UserText text, string detail)
    {
        At = DateTime.Now;
        Field = field;
        Text = text;
        Detail = detail;
    }

    public DateTime At { get; }

    public TextFieldId Field { get; }

    public UserText Text { get; }

    public string Detail { get; }

    public abstract string Outcome { get; }

    public abstract SplicePlan? Plan { get; }

    public abstract T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed);

    public sealed record Written : WriteReport
    {
        public Written(TextFieldId field, UserText text, SplicePlan.Placed plan)
            : base(field, text, Where(plan)) => PlacedPlan = plan;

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

    public sealed record Refused : WriteReport
    {
        public Refused(TextFieldId field, UserText text, SplicePlan.Overflow plan, ChatBoxLimits limits)
            : base(field, text, Overflow.Describe(plan, limits)) => OverflowPlan = plan;

        public SplicePlan.Overflow OverflowPlan { get; }
        public override string Outcome => nameof(Refused);
        public override SplicePlan? Plan => OverflowPlan;

        public override T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed) => refused(this);
    }

    public sealed record Failed : WriteReport
    {
        public Failed(TextFieldId field, UserText text, string detail)
            : base(field, text, detail) { }

        public override string Outcome => nameof(Failed);
        public override SplicePlan? Plan => null;

        public override T Match<T>(Func<Written, T> written, Func<Refused, T> refused, Func<Failed, T> failed) => failed(this);
    }

    public string Shown => Field.IsChatBox ? Text.Reveal() : Text.ToString();

    public UserText Committed => Plan?.Committed ?? Text;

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
        var line = $"{At:HH:mm:ss.fff} \"{Shown}\" {Outcome}: {Detail}";
        return Plan is not { } plan
            ? line
            : line
                + Environment.NewLine
                + "plan: "
                + plan.Match(
                    overflow: o => $"overflow controlsDropped={o.ControlsDropped} charsOver={o.CharsOver} bytesOver={o.BytesOver} linesOver={o.LinesOver}",
                    atCursor: p =>
                        $"placement={nameof(SplicePlan.Placed.AtCursor)} cursorByteOffset={p.CursorByteOffset} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}",
                    atGameCursor: p =>
                        $"placement={nameof(SplicePlan.Placed.AtGameCursor)} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}",
                    appendedAtEnd: p =>
                        $"placement={nameof(SplicePlan.Placed.AppendedAtEnd)} cursorByteOffset={p.CursorByteOffset} cursorIndexAfter={p.CursorIndexAfter} controlsDropped={p.ControlsDropped}"
                );
    }
}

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

    public WriteReport? LastReport { get; private set; }
    public string? ReadError { get; private set; }

    public ChatBoxState? Read()
    {
        try
        {
            var state = TextFieldAccess.ReadChatBox(gui);
            ReadError = null;
            return state;
        }
        catch (Exception ex)
        {
            ReadError = TextFieldAccess.Describe(ex);
            return null;
        }
    }

    public void Write(TextFieldId field, UserText text)
    {
        WriteReport report;
        try
        {
            report = Run(field, text);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Native Write: threw");
            report = new WriteReport.Failed(field, text, "threw: " + TextFieldAccess.Describe(ex));
        }

        Publish(report);
    }

    private unsafe WriteReport Run(TextFieldId field, UserText text)
    {
        var input = TextFieldAccess.Find(gui, field);
        if (input == null)
        {
            var detail = field.IsChatBox ? "ChatLog addon or its text input not found" : $"{field} is not the focused text field any more";
            return new WriteReport.Failed(field, text, detail);
        }

        var box = TextFieldAccess.ReadText(input);
        var handle = (nint)input; // a lambda cannot capture the pointer itself
        return ChatBoxSplice
            .Plan(box.RawText, box.CursorIndex, text, box.Limits, box.CursorByte)
            .Match(
                overflow: overflow => new WriteReport.Refused(field, text, overflow, box.Limits),
                atCursor: plan => InsertAtCursor((AtkComponentTextInput*)handle, field, text, plan, notifySelection: true),
                atGameCursor: plan => InsertAtCursor((AtkComponentTextInput*)handle, field, text, plan, notifySelection: false),
                appendedAtEnd: plan => SetAppended((AtkComponentTextInput*)handle, field, text, plan)
            );
    }

    private static unsafe WriteReport SetAppended(AtkComponentTextInput* input, TextFieldId field, UserText text, SplicePlan.Placed.AppendedAtEnd plan)
    {
        TextFieldAccess.SetText(input, plan.Text);
        TextFieldAccess.SetCursor(input, plan.CursorIndexAfter);
        TellWindow(input, field);
        return new WriteReport.Written(field, text, plan);
    }

    private static unsafe WriteReport InsertAtCursor(
        AtkComponentTextInput* input,
        TextFieldId field,
        UserText text,
        SplicePlan.Placed plan,
        bool notifySelection
    )
    {
        var expected = plan.CursorIndexAfter;
        // The game's splice lands at the module's before/after split, which is
        // where its next keystroke goes too, and rebuilds that split from
        // CursorPos once done — so the cursor goes in first, so that
        // the rebuilt split is after the text; the cursor write alone moves the
        // index and leaves the split, and the drawn cursor, where the splice began.
        TextFieldAccess.SetCursor(input, expected);
        TextFieldAccess.InsertText(input, plan.Committed.Reveal());
        // In a box without payloads the notice is what draws the cursor at the
        // index; in one holding an auto-translate entry the cursor is drawn
        // after the text without it. It hands the component the raw text as
        // its evaluated text too, which is right
        // only without payloads: with an auto-translate entry the two differ,
        // and the box is rebuilt from the evaluated one on the next focus-in
        // (v0.1.2:.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md).
        if (notifySelection)
            TextFieldAccess.NotifySelection(input, expected);
        TextFieldAccess.SetCursor(input, expected);
        TellWindow(input, field);
        return new WriteReport.Written(field, text, plan);
    }

    private static unsafe void TellWindow(AtkComponentTextInput* input, TextFieldId field)
    {
        if (!field.IsChatBox)
            TextFieldAccess.NotifyTextChanged(input);
    }

    private void Publish(WriteReport report)
    {
        LastReport = report;
        report.Match(
            written: written =>
            {
                log.Information("Native Write: {Summary}", written.Summary);
                log.Debug("Native Write: {Report}", written.ToString());
                return Unit.Value;
            },
            refused: refused =>
            {
                chat.Print(Strings.Overflow(refused.Detail));
                log.Warning("Native Write: refused, {Detail}", refused.Detail);
                log.Debug("Native Write: refused text: {Text}", refused.Shown);
                return Unit.Value;
            },
            failed: failed =>
            {
                log.Warning(
                    "Native Write: failed, {Detail}; the committed text is lost ({Bytes} bytes)",
                    failed.Detail,
                    Encoding.UTF8.GetByteCount(failed.Text.Reveal())
                );
                log.Debug("Native Write: lost text: {Text}", failed.Shown);
                return Unit.Value;
            }
        );
    }
}
