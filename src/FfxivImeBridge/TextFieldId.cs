namespace FfxivImeBridge;

/// <summary>
/// A node id is only unique within the component that holds it: the Free Company questionnaire's five answer fields all have node id 4, each inside its own component node.
/// The identity is therefore the window and the whole chain of node ids from the field up to the window, never an address.
/// </summary>
internal sealed record TextFieldId(string Addon, ushort AddonInstance, string NodePath)
{
    public const string ChatLogAddon = "ChatLog";

    public const string KeyboundBrawlerAddon = "KTGInput";

    public bool IsChatBox => Addon == ChatLogAddon;

    public override string ToString() => $"{Addon}#{AddonInstance}/{NodePath}";
}
