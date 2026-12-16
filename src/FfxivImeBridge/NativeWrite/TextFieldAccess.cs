using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FfxivImeBridge.Capture;
using FfxivImeBridge.Rendering;

namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The cursor is in code points and live on both the component and the input module; each field's meaning was measured in-game (v0.1.2:.scratch/ffxiv-ime-bridge/issues/04-native-buffer-settext-cursor.md).
/// </summary>
[GameEdge]
internal static unsafe class TextFieldAccess
{
    /// <summary>
    /// The Chat Box is addressed by its window, as it always has been, and takes writes without focus; any other field only while it is still the input module's target.
    /// The pointer lasts the caller's frame.
    /// </summary>
    public static AtkComponentTextInput* Find(IGameGui gui, TextFieldId field)
    {
        return field.IsChatBox ? FindChatBox(gui) : TextFieldFocus.Resolve(field);
    }

    private static AtkComponentTextInput* FindChatBox(IGameGui gui)
    {
        var addon = gui.GetAddonByName<AddonChatLog>(TextFieldId.ChatLogAddon);
        return addon == null ? null : addon->TextInput;
    }

    public static CommandPlace CommandPlaceOf(IGameGui gui, TextFieldId field)
    {
        if (field.IsChatBox)
        {
            var chat = FindChatBox(gui);
            return new CommandPlace(chat != null && chat->RawString.AsSpan().IsEmpty, 0);
        }
        var input = field.IsMacroText ? TextFieldFocus.Resolve(field) : null;
        if (input == null || TextLines.Locate(input->RawString.AsSpan(), CursorIndexOf(input), CursorByteOf(input)) is not { } at)
            return new CommandPlace(false, -1);
        return new CommandPlace(at.LineStart == at.Cursor, at.Line);
    }

    /// <summary>
    /// Null while the chat window is not on screen; the game hides its windows in cutscenes and loading screens.
    /// The input's text node reports hidden while the Chat Box is empty, but the game keeps its position up to date.
    /// </summary>
    public static ChannelLabel? ChannelLabel(IGameGui gui)
    {
        var addon = gui.GetAddonByName<AddonChatLog>(TextFieldId.ChatLogAddon);
        if (addon == null || !addon->IsVisible || addon->CurrentChannelTextNode == null)
            return null;
        var input = addon->TextInput;
        if (input == null || input->AtkTextNode == null)
            return null;
        var text = addon->CurrentChannelTextNode;
        return new ChannelLabel(
            Box(&text->AtkResNode)!.Value,
            input->AtkTextNode->AtkResNode.ScreenX,
            text->FontSize,
            AccumulatedScaleY(&text->AtkResNode),
            text->TextColor.RGBA,
            text->EdgeColor.RGBA
        );
    }

    public static ChatBoxStyle? Style(IGameGui gui, TextFieldId field)
    {
        var input = Find(gui, field);
        return input == null ? null : Style(input);
    }

    /// <summary>
    /// The Chat Box's IME colour, for every Text Field: the game's window files give the Chat Box a green of its own and the other fields only an entry of the theme's colour table.
    /// </summary>
    public static Vector4? PreeditInk(IGameGui gui)
    {
        var input = FindChatBox(gui);
        return input == null ? null : Style(input).PreeditInk;
    }

    private static ChatBoxStyle Style(AtkComponentTextInput* input)
    {
        var text = input->AtkTextNode;
        var handlerColour = input->HandlerValues.IMEColor;
        return new ChatBoxStyle(
            FontSizePt: text == null ? (byte)0 : text->FontSize,
            FontType: text == null ? (byte)0 : text->AlignmentFontType,
            Scale: text == null ? 1f : AccumulatedScaleY(&text->AtkResNode),
            ImeColor: input->ComponentTextData.IMEColor.RGBA,
            HandlerImeColor: IntValue(handlerColour) is { } v ? unchecked((uint)v) : null,
            CandidateColor: input->ComponentTextData.CandidateColor.RGBA
        );
    }

    public static CursorAnchor? CursorAnchor(IGameGui gui, TextFieldId field)
    {
        var input = Find(gui, field);
        if (input == null)
            return null;

        var text = input->AtkTextNode;
        var cursorNode = input->CursorContainer;
        var multiLine = input->ComponentTextData.Flags2.HasFlag(TextInputFlags2.MultiLine);
        var pitch = text == null ? 0f : Rendering.CursorAnchor.LinePitch(text->FontSize, text->LineSpacing, AccumulatedScaleY(&text->AtkResNode));
        if (cursorNode != null)
        {
            return Rendering.CursorAnchor.OfCursorNode(
                cursorNode->ScreenX,
                cursorNode->ScreenY,
                text == null ? cursorNode->ScreenY : text->AtkResNode.ScreenY,
                multiLine,
                pitch
            );
        }

        if (text == null)
            return null;
        var node = &text->AtkResNode;
        var raw = input->RawString.AsSpan();
        var at = TextLines.Locate(raw, CursorIndexOf(input), CursorByteOf(input));
        var lineStart = at?.LineStart.Value ?? 0;
        var cursor = at?.Cursor.Value ?? raw.Length;
        return Rendering.CursorAnchor.OfMeasuredText(node->ScreenX, node->ScreenY, MeasureWidth(text, raw[lineStart..cursor]), at?.Line ?? 0, pitch);
    }

    private static ByteOffset? CursorByteOf(AtkComponentTextInput* input)
    {
        var module = Module();
        return IsModuleTarget(module, input) ? new ByteOffset(module->RawTextBeforeSelection.Length) : null;
    }

    private static CodePointIndex? CursorIndexOf(AtkComponentTextInput* input)
    {
        var module = Module();
        return CursorIndex.Live(IsModuleTarget(module, input), module->CursorPos, input->CursorPos);
    }

    private static float AccumulatedScaleY(AtkResNode* node)
    {
        var scale = 1f;
        for (var n = node; n != null; n = n->ParentNode)
            scale *= n->ScaleY;
        return scale;
    }

    public static ChatBoxText ReadText(AtkComponentTextInput* input)
    {
        var data = input->ComponentTextData;
        return new ChatBoxText(
            input->RawString.AsSpan().ToArray(),
            CursorIndexOf(input),
            ChatBoxLimits.Of(
                IntValue(input->HandlerValues.MaxChar),
                IntValue(input->HandlerValues.MaxByte),
                data.MaxChar,
                data.MaxByte,
                input->GetInputMaxLength(),
                data.MaxLine,
                data.Flags2.HasFlag(TextInputFlags2.MultiLine),
                IntValue(input->HandlerValues.MaxLine)
            ),
            CursorByteOf(input)
        );
    }

    public static ChatBoxState? ReadChatBox(IGameGui gui)
    {
        var input = FindChatBox(gui);
        return input == null ? null : Read(input);
    }

    private static ChatBoxState Read(AtkComponentTextInput* input)
    {
        var raw = input->RawString.AsSpan().ToArray();
        var module = Module();
        var isTarget = IsModuleTarget(module, input);
        var data = input->ComponentTextData;

        var textNode = input->AtkTextNode == null ? null : Box(&input->AtkTextNode->AtkResNode);
        var cursorNode = Box(input->CursorContainer);

        var state = new ChatBoxState(
            RawText: raw,
            EvaluatedText: input->EvaluatedString.ToString(),
            IsActive: input->IsActive,
            ComponentCursor: input->CursorPos,
            ComponentSelectionStart: input->SelectionStart,
            ComponentSelectionEnd: input->SelectionEnd,
            IsModuleTarget: isTarget,
            ModuleCursor: module->CursorPos,
            ModuleTextLength: module->TextLength,
            ModuleSelectionStart: module->SelectionStart,
            ModuleSelectionEnd: module->SelectionEnd,
            ModuleBeforeSelectionBytes: module->RawTextBeforeSelection.Length,
            ModuleSelectedBytes: module->RawSelectedText.Length,
            ModuleAfterSelectionBytes: module->RawTextAfterSelection.Length,
            ModuleInputBytes: module->RawInputString.Length,
            InputMaxLength: input->GetInputMaxLength(),
            MaxChar: data.MaxChar,
            MaxByte: data.MaxByte,
            MaxLine: data.MaxLine,
            MaxWidth: data.MaxWidth,
            HandlerMaxChar: IntValue(input->HandlerValues.MaxChar),
            HandlerMaxByte: IntValue(input->HandlerValues.MaxByte),
            TextNode: textNode,
            CursorNode: cursorNode,
            Style: Style(input),
            MeasuredCursorX: null,
            MeasureError: null,
            ModuleTexts: new ModuleStrings(
                module->RawTextBeforeSelection.ToString(),
                module->RawSelectedText.ToString(),
                module->RawTextAfterSelection.ToString(),
                module->RawInputString.ToString(),
                module->EvaluatedInputString.ToString()
            )
        );

        if (textNode is { } box && state.CursorByteOffset is { } offset)
        {
            try
            {
                state = state with { MeasuredCursorX = box.X + MeasureWidth(input->AtkTextNode, raw.AsSpan(0, offset.Value)) };
            }
            catch (Exception ex)
            {
                state = state with { MeasureError = Describe(ex) };
            }
        }

        return state;
    }

    /// <summary>
    /// The game's own splice at its cursor, as the auto-translate menu uses it.
    /// Unlike <see cref="SetText"/> it refreshes the input module's copy of the
    /// text (<c>RawInputString</c> and the split around the selection), which is
    /// what the game hands back to the component when the Chat Box loses focus;
    /// it leaves the cursor where it was.
    /// </summary>
    public static void InsertText(AtkComponentTextInput* input, string text) => input->InsertText(text, unique: false);

    /// <summary>
    /// Replaces the whole text on the component only. The module's copy is not
    /// refreshed (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/04-native-buffer-settext-cursor.md</c>), and the game hands that copy back to the component
    /// (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md</c>), so this is only for a Chat Box whose cursor cannot be trusted,
    /// where the game's own splice would land who knows where.
    /// </summary>
    public static void SetText(AtkComponentTextInput* input, ReadOnlySpan<byte> utf8)
    {
        var buffer = new byte[utf8.Length + 1]; // NUL-terminated copy for the CStringPointer
        utf8.CopyTo(buffer);
        fixed (byte* p = buffer)
            input->SetText(p);
    }

    /// <summary>
    /// The input module's own notice to the component that the selection
    /// changed — the one virtual on <c>AtkTextInputEventInterface</c> besides
    /// <c>GetOwnerNode</c> — with the selection collapsed at
    /// <paramref name="index"/>. In a Chat Box without payloads, the only call
    /// that draws the cursor at the index: a bare cursor write never moves the
    /// cursor node, and <see cref="SetText"/> puts it at the end of the text.
    /// (With an auto-translate entry the game's splice draws it after the
    /// text on its own, checked in-game.) The component
    /// copies the struct's two strings into its raw and its evaluated string,
    /// and the evaluated one is what the game rebuilds the box from on the next
    /// focus-in — so both are the module's raw input string, which the game's
    /// splice has just refreshed. Not its evaluated string or
    /// <c>TextLength</c>: the splice leaves those as the old text plus the new,
    /// and passed on they bring the box back as that, cut to the raw length
    /// (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/20-drawn-cursor-after-native-write.md</c>).
    /// Raw and evaluated are the same only for text without payloads, so the
    /// caller leaves the notice out for a Chat Box holding an auto-translate
    /// entry. Only while the module targets the field.
    /// </summary>
    public static void NotifySelection(AtkComponentTextInput* input, CodePointIndex index)
    {
        var module = Module();
        if (!IsModuleTarget(module, input))
            return;
        var raw = &module->RawInputString;
        var info = new AtkTextInput.TextSelectionInfo
        {
            CharactersAdded = 0,
            SelectionStart = checked((ushort)index.Value),
            SelectionEnd = checked((ushort)index.Value),
            StringLength = checked((ushort)ChatBoxSplice.NoticeLength(raw->AsSpan(), input->ComponentTextData.MaxChar)),
            String1 = raw,
            String2 = raw,
        };
        input->UpdateTextSelection(&info);
    }

    /// <summary>
    /// What the game's own typing sends the window after each keystroke; a search or macro window may not notice text it was never told changed.
    /// Never Enter: the plugin does not press Search or Save for the player.
    /// </summary>
    public static void NotifyTextChanged(AtkComponentTextInput* input)
    {
        var addon = input->OwnerAddon;
        if (addon == null || input->Callback == null)
            return;
        input->Callback(addon, InputCallbackType.TextChanged, input->RawString.StringPtr, input->EvaluatedString.StringPtr, input->CallbackEventKind);
    }

    public static void SetCursor(AtkComponentTextInput* input, CodePointIndex index)
    {
        input->CursorPos = index.Value;
        input->SelectionStart = index.Value;
        input->SelectionEnd = index.Value;

        var module = Module();
        if (!IsModuleTarget(module, input))
            return;
        var s = checked((short)index.Value);
        module->CursorPos = s;
        module->SelectionStart = s;
        module->SelectionEnd = s;
    }

    public static string Describe(Exception ex) => ex.GetType().Name + ": " + ex.Message;

    private static bool IsModuleTarget(AtkTextInput* module, AtkComponentTextInput* input) =>
        module->TargetTextInputEventInterface == &input->AtkTextInputEventInterface;

    private static AtkTextInput* Module()
    {
        var atk = RaptureAtkModule.Instance();
        if (atk == null)
            throw new InvalidOperationException("RaptureAtkModule is not available");
        return &atk->AtkModule.TextInput;
    }

    private static float MeasureWidth(AtkTextNode* node, ReadOnlySpan<byte> prefix)
    {
        if (prefix.IsEmpty)
            return 0f;
        var buffer = new byte[prefix.Length + 1];
        prefix.CopyTo(buffer);
        ushort width,
            height;
        fixed (byte* p = buffer)
            node->GetTextDrawSize(&width, &height, p, 0, prefix.Length, considerScale: true);
        return width;
    }

    private static ScreenBox? Box(AtkResNode* node)
    {
        if (node == null)
            return null;
        return new ScreenBox(node->ScreenX, node->ScreenY, node->Width * node->GetScaleX(), node->Height * node->GetScaleY(), node->IsVisible());
    }

    private static int? IntValue(in AtkValue value) =>
        value.Type switch
        {
            AtkValueType.Int => value.Int,
            AtkValueType.UInt => (int)value.UInt,
#pragma warning disable CS0618 // String8 is the obsolete name of ConstString; naming it keeps this switch total
            AtkValueType.Undefined
            or AtkValueType.Null
            or AtkValueType.Bool
            or AtkValueType.Int64
            or AtkValueType.UInt64
            or AtkValueType.Float
            or AtkValueType.String
            or AtkValueType.WideString
            or AtkValueType.ConstString
            or AtkValueType.String8
            or AtkValueType.Vector
            or AtkValueType.Pointer
            or AtkValueType.AtkValues
            or AtkValueType.TypeMask
            or AtkValueType.Managed
            or AtkValueType.ManagedString
            or AtkValueType.ManagedVector => null,
#pragma warning restore CS0618
            _ => null,
        };
}
