using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivImeBridge.Capture;

/// <param name="WindowActive">The game window is the active window (<c>Framework.WindowInactive</c> negated); alt-tab clears it while the box keeps its native focus.</param>
internal readonly record struct FocusSnapshot(
    bool TextInputActive,
    string? OwnerAddon,
    bool UiHidden,
    bool WindowActive,
    ushort OwnerInstance = 0,
    string OwnerNodePath = "",
    bool ImeEnabled = false,
    bool MultiLine = false,
    uint MaxLine = 0,
    uint MaxByte = 0
)
{
    /// <summary>
    /// The walk resolved for every field tried in-game
    /// (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/03-keyboard-capture-no-double-input.md</c>),
    /// so an unresolved owner means "some other field", never the Chat Box.
    /// Window activity is part of it because the box keeps its native focus
    /// through an alt-tab, while fcitx5 focuses our context out for the other
    /// window's and Mozc commits: the session must see that as a loss.
    /// </summary>
    public TextFieldId? Field =>
        TextInputActive && !UiHidden && WindowActive && OwnerAddon is { } addon && Counts(addon) ? new TextFieldId(addon, OwnerInstance, OwnerNodePath) : null;

    public bool ChatBoxFocused => Field is { IsChatBox: true };

    public TextFieldGroup? Group =>
        Field is not { } id ? null
        : id.IsChatBox ? TextFieldGroup.ChatBox
        : GameFacing ? TextFieldGroup.Game
        : TextFieldGroup.Player;

    // The game states no purpose for a field; only its searches are one line with no byte limit, and these windows are not (ADR-0006, docs/adr/0006-a-fields-limits-sort-it-into-a-group.md).
    private bool GameFacing => (MaxLine == 1 && MaxByte == 0 && !MultiLine) || OwnerAddon is "SupportDesk" or "SupportDeskEdit" or "TofuImport";

    public string OwnerLabel => OwnerAddon ?? (TextInputActive ? "?" : "-");

    private bool Counts(string addon) => addon == TextFieldId.ChatLogAddon || (ImeEnabled && addon != TextFieldId.KeyboundBrawlerAddon);

    public override string ToString() =>
        $"textInputActive={TextInputActive} owner={OwnerLabel} uiHidden={UiHidden} windowActive={WindowActive} imeEnabled={ImeEnabled} multiLine={MultiLine} maxLine={MaxLine} maxByte={MaxByte} group={Group?.ToString() ?? "-"} → field={Field?.ToString() ?? "none"}";
}

[GameEdge]
internal static unsafe class TextFieldFocus
{
    public static FocusSnapshot Read(IGameGui gui)
    {
        var uiHidden = gui.GameUiHidden;
        // Window activation is a sent message, so the pump hook never sees it; the game's own flag is polled instead.
        var framework = Framework.Instance();
        var windowActive = framework == null || !framework->WindowInactive;
        var atk = RaptureAtkModule.Instance();
        if (atk == null)
            return new FocusSnapshot(false, null, uiHidden, windowActive);

        var active = atk->AtkModule.IsTextInputActive();
        var input = TargetInput(atk, out var node);
        if (!active || input == null)
            return new FocusSnapshot(active, null, uiHidden, windowActive);

        var addon = ((AtkComponentInputBase*)input)->OwnerAddon;
        var data = input->ComponentTextData;
        return new FocusSnapshot(
            active,
            addon->NameString,
            uiHidden,
            windowActive,
            addon->Id,
            NodePath(node),
            data.Flags1.HasFlag(TextInputFlags1.EnableIME),
            data.Flags2.HasFlag(TextInputFlags2.MultiLine),
            data.MaxLine,
            data.MaxByte
        );
    }

    public static AtkComponentTextInput* Resolve(TextFieldId field)
    {
        var atk = RaptureAtkModule.Instance();
        if (atk == null)
            return null;
        var input = TargetInput(atk, out var node);
        if (input == null)
            return null;
        var addon = ((AtkComponentInputBase*)input)->OwnerAddon;
        return addon->NameString == field.Addon && addon->Id == field.AddonInstance && NodePath(node) == field.NodePath ? input : null;
    }

    private static string NodePath(AtkResNode* node)
    {
        const int MaxDepth = 32;
        var path = new StringBuilder();
        var depth = 0;
        for (var n = node; n != null && depth < MaxDepth; n = n->ParentNode, depth++)
        {
            if (path.Length > 0)
                path.Insert(0, '/');
            path.Insert(0, n->NodeId);
        }
        return path.ToString();
    }

    /// <summary>
    /// Each hop is null-checked because the game clears them in an order of its own while focus moves.
    /// </summary>
    private static AtkComponentTextInput* TargetInput(RaptureAtkModule* atk, out AtkResNode* node)
    {
        node = null;
        var eventInterface = atk->AtkModule.TextInput.TargetTextInputEventInterface;
        if (eventInterface == null)
            return null;

        node = eventInterface->GetOwnerNode();
        if (node == null || (ushort)node->Type < 1000)
            return null;

        var component = ((AtkComponentNode*)node)->Component;
        if (component == null || component->GetComponentType() != ComponentType.TextInput)
            return null;

        var input = (AtkComponentTextInput*)component;
        return ((AtkComponentInputBase*)input)->OwnerAddon == null ? null : input;
    }
}
