namespace FfxivImeBridge;

/// <summary>
/// Which text field the game's focus is on, by what survives a frame: the window's name and instance and the field's node.
/// Never an address: a window closing mid-composition would leave it dangling.
/// </summary>
internal sealed record TextFieldId(string Addon, ushort AddonInstance, uint NodeId)
{
    public const string ChatLogAddon = "ChatLog";

    public const string KeyboundBrawlerAddon = "KTGInput";

    public bool IsChatBox => Addon == ChatLogAddon;

    public override string ToString() => $"{Addon}#{AddonInstance}/{NodeId}";
}
