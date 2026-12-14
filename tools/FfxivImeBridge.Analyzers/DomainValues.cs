using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// One value domain that has its own type: which primitive it was carried in, the
/// names a declaration holding it goes by, and where the type lives. The name is
/// how the codemod tells a keysym <c>uint</c> from a keycode <c>uint</c>: the
/// repository names them for what they are.
/// </summary>
internal sealed class DomainValue
{
    public DomainValue(string typeName, string typeNamespace, SpecialType primitive, string namePattern, string scope)
    {
        Scope = scope;
        TypeName = typeName;
        TypeNamespace = typeNamespace;
        Primitive = primitive;
        NamePattern = new Regex(namePattern, RegexOptions.CultureInvariant);
    }

    /// <summary>Only declarations in this namespace or below hold the domain: the Preedit's UTF-16 cursor index in the Fcitx library is not a code-point index.</summary>
    public string Scope { get; }

    public string TypeName { get; }
    public string TypeNamespace { get; }
    public SpecialType Primitive { get; }
    public Regex NamePattern { get; }

    public string FullName => TypeNamespace + "." + TypeName;
}

internal static class DomainValues
{
    /// <summary>
    /// Matched against the declared name, first letter folded to lower case. A
    /// name that merely contains a domain word (<c>Set1ScanCode</c>, which keeps
    /// the <c>E0</c> prefix and is stored in the config file) is not matched.
    /// </summary>
    public static readonly DomainValue[] All =
    [
        new("KeySym", "FfxivImeBridge.Fcitx", SpecialType.System_UInt32, @"^(keySym|\w*KeySym)$", "FfxivImeBridge"),
        new("KeyCode", "FfxivImeBridge.Fcitx", SpecialType.System_UInt32, @"^(keyCode|\w*KeyCode)$", "FfxivImeBridge"),
        new("ScanCode", "FfxivImeBridge.Fcitx", SpecialType.System_Int32, @"^scanCode$", "FfxivImeBridge"),
        new("VirtualKey", "FfxivImeBridge.Capture", SpecialType.System_Int32, @"^(virtualKey|vk)$", "FfxivImeBridge.Capture"),
        new("CodePointIndex", "FfxivImeBridge.NativeWrite", SpecialType.System_Int32, @"^(cursorIndex(After)?|codePointIndex)$", "FfxivImeBridge.NativeWrite"),
        new("ByteOffset", "FfxivImeBridge.NativeWrite", SpecialType.System_Int32, @"^(byteOffset|\w*ByteOffset)$", "FfxivImeBridge.NativeWrite"),
    ];

    public static DomainValue? For(string name, SpecialType primitive, string containingNamespace)
    {
        if (name.Length == 0)
            return null;
        var folded = char.ToLowerInvariant(name[0]) + name.Substring(1);
        foreach (var domain in All)
        {
            if (domain.Primitive == primitive && InScope(containingNamespace, domain.Scope) && domain.NamePattern.IsMatch(folded))
                return domain;
        }
        return null;
    }

    private static bool InScope(string ns, string scope) => ns == scope || ns.StartsWith(scope + ".", System.StringComparison.Ordinal);
}
