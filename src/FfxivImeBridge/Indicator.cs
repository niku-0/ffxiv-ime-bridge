using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using FfxivImeBridge.NativeWrite;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

/// <summary>
/// The channel label begins with a full-width space and a space the game reserves for its badge; no ChatLog node draws there (node dump at v0.1.2:.scratch/ffxiv-ime-bridge/issues/14-axis-font-and-vanilla-indicator.md).
/// </summary>
[GameEdge]
internal sealed class Indicator(Bridge bridge, IGameGui gui, ConfigStore config, OverlayFont font, ITextureProvider textures, string assetsDirectory)
{
    private const float Gap = 4f;

    private const float LeftOfTextEdge = 2f;
    private static readonly Vector4 Ink = new(1f, 1f, 1f, 1f);
    private static readonly Vector4 Shadow = new(0f, 0f, 0f, 0.85f);
    private static readonly Vector4 Warning = new(1f, 0.55f, 0.4f, 1f);
    private static readonly Vector2[] Outline = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1)];

    private const string HiraganaBadge = "badge-hiragana.png";
    private const string FrameBadge = "badge-frame.png";
    private static readonly Rect FrameInterior = new(2f, 2f, 19f, 20f);

    /// <summary>The texture's size on screen at 100 %, as a share of its pixels: the screenshot the crop comes from is larger than the game draws the badge, and two thirds matches it in-game.</summary>
    private const float BadgeScale = 1f / 1.50f;

    private const float BadgeSoften = 0.5f;
    private const float BadgeSoftenAlpha = 0.3f;

    private readonly string hiraganaBadgePath = Path.Combine(assetsDirectory, HiraganaBadge);
    private readonly string frameBadgePath = Path.Combine(assetsDirectory, FrameBadge);

    public bool Visible => config.Current.ShowIndicator;

    public void Draw()
    {
        if (!Visible || gui.GameUiHidden || bridge.Session is not { Forwarding: true, FocusedField: { } field, IndicatorGlyph: { } glyph })
            return;
        // The text node reports hidden while the box is empty, but its position is still valid.
        if (TextFieldAccess.TextNodeBox(gui, field) is not { } text || TextFieldAccess.Style(gui, field) is not { } style)
            return;
        var warning = glyph.State == IndicatorState.Degraded;

        if (field.IsChatBox && TextFieldAccess.ChannelLabel(gui) is { } label)
        {
            using var pushed = font.PushForIndicator(label.FontSizePt, label.Scale);
            var size = pushed.Measure(glyph.Text);
            var left = text.X - LeftOfTextEdge * label.Scale;
            var centreY = label.Box.Y + label.Box.Height / 2;
            if (config.Current.IndicatorStyle == IndicatorStyle.Badge && BadgeFor(glyph) is { } badge)
                DrawBadge(pushed, badge, left, centreY, glyph, warning ? Warning : label.Edge, label.Scale);
            else
                DrawOutlined(pushed, new Vector2(left, centreY - size.Y / 2), glyph.Text, warning ? Warning : label.Ink, label.Edge);
        }
        else
        {
            using var pushed = font.PushFor(style);
            var size = pushed.Measure(glyph.Text);
            var y = text.Y + (text.Height - size.Y) / 2;
            if (style.MultiLine && TextFieldAccess.CursorAnchor(gui, field) is { } anchor)
                y = anchor.GlyphTop(pushed.AscentAt(OverlayFontSize.ChatTextPx(style.FontSizePt, style.Scale)), pushed.Ascent);
            var at = new Vector2(text.X - size.X - Gap, y);
            DrawOutlined(pushed, at, glyph.Text, warning ? Warning : style.PreeditInk ?? Ink, Shadow);
        }
    }

    private static void DrawOutlined(PushedFont pushed, Vector2 at, string glyph, Vector4 ink, Vector4 edge)
    {
        var draw = ImGui.GetForegroundDrawList();
        var edgeColour = ImGui.GetColorU32(edge);
        foreach (var offset in Outline)
            draw.AddText(pushed.Font, pushed.SizePx, at + offset, edgeColour, glyph);
        draw.AddText(pushed.Font, pushed.SizePx, at, ImGui.GetColorU32(ink), glyph);
    }

    /// <summary>A shared texture must not be held across frames.</summary>
    private IDalamudTextureWrap? BadgeFor(IndicatorGlyph glyph) =>
        textures.GetFromFile(glyph.State == IndicatorState.Hiragana ? hiraganaBadgePath : frameBadgePath).GetWrapOrDefault();

    private static void DrawBadge(PushedFont pushed, IDalamudTextureWrap badge, float left, float centreY, IndicatorGlyph glyph, Vector4 ink, float scale)
    {
        var draw = ImGui.GetForegroundDrawList();
        scale *= BadgeScale;
        var size = badge.Size * scale;
        var min = new Vector2(left, MathF.Round(centreY - size.Y / 2));
        draw.AddImage(badge.Handle, min, min + size);
        if (glyph.State == IndicatorState.Hiragana)
            return;

        var interiorMin = min + new Vector2(FrameInterior.X, FrameInterior.Y) * scale;
        var interiorSize = new Vector2(FrameInterior.Width, FrameInterior.Height) * scale;
        var inkBox = pushed.InkOf(glyph.Text);
        var at = interiorMin + (interiorSize - new Vector2(inkBox.Width, inkBox.Height)) / 2 - new Vector2(inkBox.X, inkBox.Y);
        var soft = ImGui.GetColorU32(ink with { W = ink.W * BadgeSoftenAlpha });
        foreach (var direction in Outline)
            draw.AddText(pushed.Font, pushed.SizePx, at + direction * BadgeSoften, soft, glyph.Text);
        draw.AddText(pushed.Font, pushed.SizePx, at, ImGui.GetColorU32(ink), glyph.Text);
    }
}
