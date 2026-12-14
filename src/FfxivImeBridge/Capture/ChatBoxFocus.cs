using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FfxivImeBridge.Capture;

/// <param name="WindowActive">The game window is the active window (<c>Framework.WindowInactive</c> negated); alt-tab clears it while the box keeps its native focus.</param>
internal readonly record struct FocusSnapshot(bool TextInputActive, string? OwnerAddon, bool UiHidden, bool WindowActive)
{
    public const string ChatLogAddon = "ChatLog";

    /// <summary>
    /// The walk resolved for every field tried in-game
    /// (<c>v0.1.2:.scratch/ffxiv-ime-bridge/issues/03-keyboard-capture-no-double-input.md</c>),
    /// so an unresolved owner means "some other field", never the Chat Box.
    /// Window activity is part of it because the box keeps its native focus
    /// through an alt-tab, while fcitx5 focuses our context out for the other
    /// window's and Mozc commits: the session must see that as a loss.
    /// </summary>
    public bool ChatBoxFocused => TextInputActive && !UiHidden && WindowActive && OwnerAddon == ChatLogAddon;

    public string OwnerLabel => OwnerAddon ?? (TextInputActive ? "?" : "-");

    public override string ToString() =>
        $"textInputActive={TextInputActive} owner={OwnerLabel} uiHidden={UiHidden} windowActive={WindowActive} → chatBoxFocused={ChatBoxFocused}";
}

[GameEdge]
internal static unsafe class ChatBoxFocus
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
        return new FocusSnapshot(active, active ? OwnerAddonName(atk) : null, uiHidden, windowActive);
    }

    /// <summary>
    /// Each hop is null-checked because the game clears them in an order of its own while focus moves.
    /// </summary>
    private static string? OwnerAddonName(RaptureAtkModule* atk)
    {
        var eventInterface = atk->AtkModule.TextInput.TargetTextInputEventInterface;
        if (eventInterface == null)
            return null;

        var node = eventInterface->GetOwnerNode();
        if (node == null || (ushort)node->Type < 1000)
            return null;

        var component = ((AtkComponentNode*)node)->Component;
        if (component == null || component->GetComponentType() != ComponentType.TextInput)
            return null;

        var addon = ((AtkComponentInputBase*)component)->OwnerAddon;
        return addon == null ? null : addon->NameString;
    }
}
