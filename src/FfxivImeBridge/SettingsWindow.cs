using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using FfxivImeBridge.Capture;

namespace FfxivImeBridge;

[GameEdge]
internal sealed class SettingsWindow : Window
{
    private const float FontSizeMin = 8f;
    private const float FontSizeMax = 48f;

    private const float FontSizeFirstOverride = 16f;

    private const float SliderWidthInFontHeights = 8f;
    private const float BubbleWidthInFontHeights = 23f;
    private const float StatusDotInFontHeights = 0.75f;
    private const float GroupGapInFontHeights = 0.5f;

    private readonly Bridge bridge;
    private readonly KeyboardCapture? capture;
    private readonly ConfigStore config;
    private readonly ITextureProvider textures;
    private readonly string hiraganaBadgePath;

    private ChordModifiers refusedModifier;

    public SettingsWindow(Bridge bridge, KeyboardCapture? capture, ConfigStore config, ITextureProvider textures, string assetsDirectory)
        : base(Strings.SettingsTitle + "###FfxivImeBridgeSettings")
    {
        this.bridge = bridge;
        this.capture = capture;
        this.config = config;
        this.textures = textures;
        hiraganaBadgePath = Path.Combine(assetsDirectory, Indicator.HiraganaBadge);
        Flags = ImGuiWindowFlags.AlwaysAutoResize;
    }

    private Configuration Current => config.Current;

    public override void OnClose()
    {
        if (capture is { CapturingToggleKey: true })
            capture.CancelToggleKeyCapture();
    }

    public override void Draw()
    {
        if (capture is { } hook)
            DrawSettings(hook);
        else
            ImGui.TextUnformatted(Strings.WindowsOnly);
    }

    private void DrawSettings(KeyboardCapture hook)
    {
        var column = ControlColumn();
        DrawConnection(column);
        ImGui.Separator();
        DrawForwarding(hook, column);
        ImGui.Separator();
        DrawIndicator(column);
        ImGui.Separator();
        DrawFontSize();
    }

    private static float ControlColumn()
    {
        var widest = MathF.Max(
            ImGui.CalcTextSize(Strings.TextFieldsLabel).X,
            MathF.Max(ImGui.CalcTextSize(Strings.ToggleKeyLabel).X, ImGui.CalcTextSize(Strings.StartupLabel).X)
        );
        var style = ImGui.GetStyle();
        return ImGui.GetCursorPosX() + style.IndentSpacing + widest + style.ItemSpacing.X;
    }

    private static void RowLabel(string label, float column)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(column);
    }

    private void DrawConnection(float column)
    {
        var session = bridge.Session;
        var (colour, status) =
            bridge.Reconnecting ? (ImGuiColors.DalamudOrange, Strings.StatusConnecting)
            : bridge.Inert ? (ImGuiColors.DalamudRed, Strings.StatusNotReachable)
            : session is null ? (ImGuiColors.DalamudOrange, Strings.StatusConnecting)
            : session.ConnectionLost ? (ImGuiColors.DalamudRed, Strings.StatusConnectionLost)
            : session.Degraded ? (ImGuiColors.DalamudOrange, Strings.StatusNotAnswering)
            : (ImGuiColors.HealerGreen, Strings.StatusConnected);

        RowLabel(Strings.Fcitx5Label, column);
        var dot = ImGui.GetFontSize() * StatusDotInFontHeights;
        var at = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddCircleFilled(at + new Vector2(dot, ImGui.GetFrameHeight()) / 2, dot / 2, ImGui.GetColorU32(colour));
        ImGui.Dummy(new Vector2(dot, ImGui.GetFrameHeight()));
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(status);

        ImGui.SameLine(column + dot + ImGui.GetStyle().ItemSpacing.X * 2 + WidestStatus());
        using (ImRaii.Disabled(bridge.Reconnecting))
        {
            if (ImGui.Button(Strings.Reconnect))
                bridge.Reconnect();
        }
    }

    private static float WidestStatus() =>
        new[] { Strings.StatusConnected, Strings.StatusConnecting, Strings.StatusNotReachable, Strings.StatusNotAnswering, Strings.StatusConnectionLost }.Max(
            status => ImGui.CalcTextSize(status).X
        );

    private void DrawForwarding(KeyboardCapture hook, float column)
    {
        var session = bridge.Session;
        var forwarding = session?.Forwarding ?? false;
        using (ImRaii.Disabled(session is null))
        {
            if (ImGui.Checkbox(Strings.ForwardingLabel, ref forwarding))
                bridge.SetForwarding(forwarding);
        }

        ImGui.Indent();
        RowLabel(Strings.TextFieldsLabel, column);
        Bubble(Strings.TextFieldsHelp);
        var chatBox = true;
        using (ImRaii.Disabled())
            ImGui.Checkbox(Strings.ChatBoxLabel, ref chatBox);
        ImGui.SetCursorPosX(column);
        DrawFieldGroup(Strings.GameFieldsLabel, Strings.GameFieldsHelp, TextFieldGroup.Game, on => Current.GameFields = on);
        ImGui.SetCursorPosX(column);
        DrawFieldGroup(Strings.PlayerFieldsLabel, Strings.PlayerFieldsHelp, TextFieldGroup.Player, on => Current.PlayerFields = on);
        ImGui.Dummy(new Vector2(0, ImGui.GetFontSize() * GroupGapInFontHeights));
        DrawToggleKey(hook, column);
        DrawStartup(column);
        ImGui.Unindent();
    }

    private void DrawFieldGroup(string label, string help, TextFieldGroup group, Action<bool> choose)
    {
        var on = bridge.Composes(group);
        if (ImGui.Checkbox(label, ref on))
        {
            choose(on);
            config.Save();
        }
        Bubble(help);
    }

    private void DrawToggleKey(KeyboardCapture hook, float column)
    {
        RowLabel(Strings.ToggleKeyLabel, column);
        var modifiers = Current.ToggleKey.Modifiers;
        ModifierCheckbox("Ctrl", ChordModifiers.Ctrl, modifiers);
        ImGui.SameLine();
        ModifierCheckbox("Alt", ChordModifiers.Alt, modifiers);
        ImGui.SameLine();
        ModifierCheckbox("Shift", ChordModifiers.Shift, modifiers);
        ImGui.SameLine();
        DrawKeyButton(hook);
    }

    private void ModifierCheckbox(string label, ChordModifiers flag, ChordModifiers modifiers)
    {
        var on = modifiers.HasFlag(flag);
        if (ImGui.Checkbox(label, ref on))
        {
            var chosen = on ? Current.ToggleKey.Modifiers | flag : Current.ToggleKey.Modifiers & ~flag;
            refusedModifier = chosen == ChordModifiers.None ? flag : ChordModifiers.None;
            if (chosen != ChordModifiers.None)
                SetToggleKey(Current.ToggleKey with { Modifiers = chosen });
        }

        if (refusedModifier != flag)
            return;
        if (ImGui.IsItemHovered())
            Tooltip(Strings.ToggleKeyNeedsModifier);
        else
            refusedModifier = ChordModifiers.None;
    }

    private void DrawKeyButton(KeyboardCapture hook)
    {
        var capturing = hook.CapturingToggleKey;
        var face = capturing ? Strings.PressingAKey : Current.ToggleKey.DescribeKey(Win32KeyNames.NameFor);
        var width = MathF.Max(ImGui.CalcTextSize(face).X, ImGui.CalcTextSize(Strings.PressingAKey).X) + ImGui.GetStyle().FramePadding.X * 2;
        if (ImGui.Button(face + "###ToggleKeyCapture", new Vector2(width, 0)))
        {
            if (capturing)
                hook.CancelToggleKeyCapture();
            else
                hook.BeginToggleKeyCapture(OnToggleKeyCaptured);
        }
        if (hook.CapturingToggleKey)
            Bubble(Strings.CaptureHelp);
    }

    private void OnToggleKeyCaptured(ToggleKey? pressed)
    {
        if (pressed is not { } key)
            return;
        var modifiers =
            key.Modifiers != ChordModifiers.None ? key.Modifiers
            : Current.ToggleKey.Modifiers != ChordModifiers.None ? Current.ToggleKey.Modifiers
            : ToggleKey.Default.Modifiers;
        SetToggleKey(new ToggleKey(modifiers, key.ScanCode));
    }

    private void SetToggleKey(ToggleKey key)
    {
        Current.ToggleKey = key;
        config.Save();
    }

    private void DrawStartup(float column)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Strings.StartupLabel);
        Bubble(Strings.StartupHelp);
        ImGui.SameLine(column);
        StartupRadio(Strings.StartupRememberLast, StartupBehaviour.RememberLast);
        ImGui.SameLine();
        StartupRadio(Strings.StartupAlwaysOff, StartupBehaviour.AlwaysOff);
        ImGui.SameLine();
        StartupRadio(Strings.StartupAlwaysOn, StartupBehaviour.AlwaysOn);
    }

    private void StartupRadio(string label, StartupBehaviour value)
    {
        if (!ImGui.RadioButton(label, Current.Startup == value) || Current.Startup == value)
            return;
        Current.Startup = value;
        config.Save();
    }

    private void DrawIndicator(float column)
    {
        var show = Current.ShowIndicator;
        if (ImGui.Checkbox(Strings.ShowIndicator, ref show))
        {
            Current.ShowIndicator = show;
            config.Save();
        }
        Bubble(Strings.ShowIndicatorHelp);

        ImGui.Indent();
        using (ImRaii.Disabled(!show))
        {
            RowLabel(Strings.IndicatorStyleHeading, column);
            IndicatorStyleRadio(Strings.IndicatorStyleLabel, IndicatorStyle.Label);
            ImGui.SameLine();
            IndicatorStyleRadio(Strings.IndicatorStyleBadge, IndicatorStyle.Badge);
            DrawBadgePicture();
        }
        ImGui.Unindent();
    }

    private void IndicatorStyleRadio(string label, IndicatorStyle value)
    {
        if (ImGui.RadioButton(label, Current.IndicatorStyle == value))
            ChooseIndicatorStyle(value);
    }

    private void DrawBadgePicture()
    {
        // A shared texture must not be held across frames.
        if (textures.GetFromFile(hiraganaBadgePath).GetWrapOrDefault() is not { } badge)
            return;
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetStyle().FramePadding.Y);
        ImGui.Image(badge.Handle, badge.Size * (ImGui.GetTextLineHeight() / badge.Size.Y));
        if (ImGui.IsItemClicked())
            ChooseIndicatorStyle(IndicatorStyle.Badge);
    }

    private void ChooseIndicatorStyle(IndicatorStyle value)
    {
        if (Current.IndicatorStyle == value)
            return;
        Current.IndicatorStyle = value;
        config.Save();
    }

    private void DrawFontSize()
    {
        var match = Current.FontSizeOverride == 0f;
        if (ImGui.Checkbox(Strings.FontSizeMatch, ref match))
        {
            Current.FontSizeOverride = match ? 0f : FontSizeFirstOverride;
            config.Save();
        }
        Bubble(Strings.FontSizeMatchHelp);
        if (match)
            return;

        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * SliderWidthInFontHeights);
        var size = Current.FontSizeOverride;
        if (ImGui.SliderFloat("##ComposingTextSize", ref size, FontSizeMin, FontSizeMax, "%.0f px"))
            Current.FontSizeOverride = size;
        if (ImGui.IsItemDeactivatedAfterEdit())
            config.Save();
    }

    private static void Bubble(string text)
    {
        if (ImGui.IsItemHovered())
            Tooltip(text);
    }

    private static void Tooltip(string text)
    {
        using var border = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1f);
        using var tooltip = ImRaii.Tooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * BubbleWidthInFontHeights);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }
}
