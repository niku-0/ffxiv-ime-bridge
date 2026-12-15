using System.Numerics;

namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// Colours are the game's ByteColor as one uint: R, G, B, A at offsets 0-3, so R is the low byte and A the high one (ImGui's layout).
/// </summary>
internal readonly record struct ChatBoxStyle(
    byte FontSizePt,
    byte FontType,
    float Scale,
    uint ImeColor,
    uint? HandlerImeColor,
    uint CandidateColor,
    bool MultiLine = false
)
{
    private const int MinAlpha = 0x80;

    private const int MinBrightness = 0x60;

    public uint ImeColorInUse => HandlerImeColor is > 0 and var handler ? handler : ImeColor;

    public Vector4? PreeditInk => Readable(ImeColorInUse) ? ToVector(ImeColorInUse) : null;

    private static bool Readable(uint rgba)
    {
        var (r, g, b, a) = Channels(rgba);
        return a >= MinAlpha && Math.Max(r, Math.Max(g, b)) >= MinBrightness;
    }

    internal static Vector4 ToVector(uint rgba)
    {
        var (r, g, b, a) = Channels(rgba);
        return new Vector4(r, g, b, a) / 255f;
    }

    private static (byte R, byte G, byte B, byte A) Channels(uint rgba) => ((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16), (byte)(rgba >> 24));

    public override string ToString() =>
        $"font size={FontSizePt}pt type={FontType} scale={Scale:0.###} ime colour uld=#{ImeColor:X8} handler={(HandlerImeColor is { } h ? $"#{h:X8}" : "-")} candidate colour=#{CandidateColor:X8}";
}

internal readonly record struct ChannelLabel(ScreenBox Box, byte FontSizePt, float Scale, uint TextColor, uint EdgeColor)
{
    public Vector4 Ink => ChatBoxStyle.ToVector(TextColor);
    public Vector4 Edge => ChatBoxStyle.ToVector(EdgeColor);
}
