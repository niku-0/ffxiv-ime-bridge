using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin.Services;
using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Rendering;

/// <summary>
/// An atlas of the plugin's own, which Dalamud's global scale leaves alone, so a requested pixel size is the size on screen.
/// </summary>
[GameEdge]
internal sealed class OverlayFont : IDisposable
{
    private readonly IFontAtlas atlas;
    private readonly ConfigStore config;
    private readonly Slot overlay;
    private readonly Slot indicator;

    public OverlayFont(IUiBuilder ui, ConfigStore config, IPluginLog log)
    {
        this.config = config;
        atlas = ui.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, isGlobalScaled: false, "FfxivImeBridge overlay");
        overlay = new Slot(atlas, log);
        indicator = new Slot(atlas, log);
    }

    public PushedFont PushFor(ChatBoxStyle style) => Push(overlay, OverlayFontSize.Choose(style.FontSizePt, style.Scale, config.Current.FontSizeOverride));

    public PushedFont PushForIndicator(byte labelFontSizePt, float labelScale) =>
        Push(indicator, OverlayFontSize.Choose(labelFontSizePt, labelScale, overridePx: 0f));

    private static PushedFont Push(Slot slot, float sizePx)
    {
        var pop = slot.At(sizePx).Push();
        return new PushedFont(pop, ImGui.GetFont(), sizePx);
    }

    /// <summary>Handles before the atlas: a handle outliving its atlas is what Dalamud warns about.</summary>
    public void Dispose()
    {
        overlay.Dispose();
        indicator.Dispose();
        atlas.Dispose();
    }

    private sealed class Slot(IFontAtlas atlas, IPluginLog log) : IDisposable
    {
        private IFontHandle? current;
        private float currentPx;
        private IFontHandle? pending;
        private float pendingPx;

        public IFontHandle At(float wantedPx)
        {
            if (pending is not null && (pending.Available || pending.LoadException is not null))
            {
                if (pendingPx == wantedPx || current is null)
                {
                    current?.Dispose();
                    current = pending;
                    currentPx = pendingPx;
                }
                else
                {
                    pending.Dispose();
                }
                pending = null;
            }

            if (pending is null && (current is null || wantedPx != currentPx))
            {
                pending = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamily.Axis, wantedPx));
                pendingPx = wantedPx;
                atlas.BuildFontsAsync().OnFault(ex => log.Warning(ex, "Overlay font: building AXIS at {Size} px failed", wantedPx));
            }
            return current ?? pending!;
        }

        public void Dispose()
        {
            pending?.Dispose();
            current?.Dispose();
        }
    }
}

[GameEdge]
internal readonly struct PushedFont(IDisposable pop, ImFontPtr font, float sizePx) : IDisposable
{
    public ImFontPtr Font => font;
    public float SizePx => sizePx;

    public Vector2 Measure(string text) => ImGui.CalcTextSizeA(font, sizePx, float.MaxValue, 0f, text, out _);

    public float Ascent => AscentAt(sizePx);

    /// <summary>
    /// For an AXIS handle this is the fdt's own ascent, where the game draws the Chat Box text's baseline.
    /// </summary>
    public float AscentAt(float atPx) => font.Ascent * atPx / font.FontSize;

    public unsafe Rect InkOf(string text)
    {
        var glyph = font.FindGlyph(text.Length > 0 ? text[0] : ' ');
        var scale = sizePx / font.FontSize;
        return new Rect(glyph->X0 * scale, glyph->Y0 * scale, (glyph->X1 - glyph->X0) * scale, (glyph->Y1 - glyph->Y0) * scale);
    }

    public void Dispose() => pop.Dispose();
}
