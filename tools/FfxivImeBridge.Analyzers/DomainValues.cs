using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace FfxivImeBridge.Analyzers;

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

    public string Scope { get; }

    public string TypeName { get; }
    public string TypeNamespace { get; }
    public SpecialType Primitive { get; }
    public Regex NamePattern { get; }
}

internal static class DomainValues
{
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
