namespace FfxivImeBridge;

/// <summary>
/// A node id is only unique within the component that holds it: the Free Company questionnaire's five answer fields all have node id 4, each inside its own component node.
/// The identity is therefore the window and the whole chain of node ids from the field up to the window, never an address.
/// </summary>
internal sealed record TextFieldId(string Addon, ushort AddonInstance, string NodePath)
{
    public const string ChatLogAddon = "ChatLog";

    public const string KeyboundBrawlerAddon = "KTGInput";

    public const string MacroAddon = "Macro";

    public const string MacroTextNode = "119";

    public bool IsChatBox => Addon == ChatLogAddon;

    public bool IsMacroText => Addon == MacroAddon && (NodePath == MacroTextNode || NodePath.EndsWith("/" + MacroTextNode, StringComparison.Ordinal));

    public bool TakesCommands => IsChatBox || IsMacroText;

    public override string ToString() => $"{Addon}#{AddonInstance}/{NodePath}";
}
