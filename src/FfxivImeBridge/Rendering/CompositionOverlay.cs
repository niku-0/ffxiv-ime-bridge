using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Rendering;

[GameEdge]
internal sealed class CompositionOverlay(GameThreadDriver driver, IGameGui gui, OverlayFont font)
{
    private static readonly Vector4 Background = new(0.07f, 0.07f, 0.09f, 1f);
    private static readonly Vector4 Highlight = new(0.22f, 0.42f, 0.8f, 1f);
    private static readonly Vector4 Ink = new(1f, 1f, 1f, 1f);
    private static readonly Vector4 Muted = new(0.7f, 0.7f, 0.72f, 1f);

    public CompositionPlan? LastPlan { get; private set; }

    public PreeditPlacement? LastPreedit { get; private set; }

    public void Draw()
    {
        LastPlan = null;
        LastPreedit = null;
        if (gui.GameUiHidden || driver.FrameComposition is not { } state || driver.FocusedField is not { } field)
            return;
        if (state.Preedit.IsEmpty || TextFieldAccess.CursorAnchor(gui, field) is not { } anchor || TextFieldAccess.Style(gui, field) is not { } style)
            return;

        using var pushed = font.PushFor(style);
        var (imFont, fontSize) = (pushed.Font, pushed.SizePx);
        var chatAscent = pushed.AscentAt(OverlayFontSize.ChatTextPx(style.FontSizePt, style.Scale));
        var metrics = new TextMetrics(fontSize, pushed.Ascent, chatAscent, text => pushed.Measure(text).X);
        CompositionLayout
            .Plan(state, anchor, ImGui.GetMainViewport().Size, metrics)
            .Match(
                nothing: _ => Unit.Value,
                showing: plan =>
                {
                    LastPlan = plan;
                    LastPreedit = new PreeditPlacement(anchor.TextTop, anchor.Y, plan.PreeditBox.Y, metrics.Ascent, chatAscent);
                    DrawPlan(plan, imFont, fontSize, TextFieldAccess.PreeditInk(gui) ?? Ink);
                    return Unit.Value;
                }
            );
    }

    private static void DrawPlan(CompositionPlan.Showing plan, ImFontPtr imFont, float fontSize, Vector4 preeditInk)
    {
        var draw = ImGui.GetForegroundDrawList();
        foreach (var op in plan.Ops)
        {
            op.Match(
                fill =>
                {
                    draw.AddRectFilled(new Vector2(fill.Rect.X, fill.Rect.Y), new Vector2(fill.Rect.Right, fill.Rect.Bottom), Colour(fill.Paint, preeditInk));
                    return Unit.Value;
                },
                text =>
                {
                    draw.AddText(imFont, fontSize, text.At, Colour(text.Paint, preeditInk), text.Value);
                    if (text.Bold)
                    {
                        draw.AddText(imFont, fontSize, text.At + new Vector2(1, 0), Colour(text.Paint, preeditInk), text.Value);
                    }
                    return Unit.Value;
                },
                line =>
                {
                    draw.AddLine(line.From, line.To, Colour(line.Paint, preeditInk), 1f);
                    return Unit.Value;
                }
            );
        }
    }

    private static uint Colour(Paint paint, Vector4 preeditInk) =>
        ImGui.GetColorU32(
            paint switch
            {
                Paint.Background => Background,
                Paint.Highlight or Paint.Selected => Highlight,
                Paint.Muted => Muted,
                Paint.Preedit => preeditInk,
                Paint.Ink or Paint.Cursor => Ink,
                _ => Ink,
            }
        );
}
