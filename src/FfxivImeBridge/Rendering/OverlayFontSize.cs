namespace FfxivImeBridge.Rendering;

internal static class OverlayFontSize
{
    /// <summary>
    /// The text node's <c>FontSize</c> is the game's pt unit — the fdt files are
    /// AXIS_12, AXIS_14, … and AXIS_12 draws 16 px lines at 100 % — so px = pt × 4/3,
    /// the same rule Dalamud's <c>GameFontStyle</c> applies (<c>SizePx = SizePt × 4/3</c>).
    /// </summary>
    private const float PixelsPerPoint = 4f / 3f;

    private const byte DefaultPt = 12;

    public const float MinimumPx = 8f;

    public static float Choose(byte? nodeFontSizePt, float scale, float overridePx)
    {
        var px = overridePx > 0f ? overridePx : ChatTextPx(nodeFontSizePt, scale);
        return Math.Max(MinimumPx, MathF.Round(px));
    }

    public static float ChatTextPx(byte? nodeFontSizePt, float scale) => (nodeFontSizePt is > 0 and var pt ? pt : DefaultPt) * PixelsPerPoint * scale;
}
