using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

internal enum IndicatorState
{
    Degraded,

    Hiragana,

    Letter,
}

internal readonly record struct IndicatorGlyph(IndicatorState State, string Text)
{
    public static readonly IndicatorGlyph Degraded = new(IndicatorState.Degraded, "!");

    public static readonly IndicatorGlyph KeyboardLayout = new(IndicatorState.Letter, "A");

    private static readonly IndicatorGlyph Hiragana = new(IndicatorState.Hiragana, "あ");

    private static readonly Dictionary<string, IndicatorGlyph> MozcModes = new()
    {
        ["fcitx_mozc_direct"] = new(IndicatorState.Letter, "A"),
        ["fcitx_mozc_alpha_half"] = new(IndicatorState.Letter, "半"),
        ["fcitx_mozc_alpha_full"] = new(IndicatorState.Letter, "全"),
        ["fcitx_mozc_katakana_full"] = new(IndicatorState.Letter, "ア"),
        ["fcitx_mozc_katakana_half"] = new(IndicatorState.Letter, "ｱ"),
    };

    public static IndicatorGlyph For(InputMethodInfo inputMethod, string? trayIcon) =>
        inputMethod.UniqueName switch
        {
            "mozc" => trayIcon is not null && MozcModes.TryGetValue(trayIcon, out var mode) ? mode : Hiragana,
            var name when name.StartsWith("keyboard-", StringComparison.Ordinal) => KeyboardLayout,
            var name => new(IndicatorState.Letter, name[..1].ToUpperInvariant()),
        };
}
