using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace FfxivImeBridge.CodeShape.Tests;

/// <summary>
/// Fails on each type or member of the production projects that no production code names. Tests do not count: a member
/// only a test calls is unused. A public member of the Fcitx library that the plugin and the transport probe reach
/// neither directly nor through the signature of a member they use is also reported, as internal-only, because the
/// library's own callers can see it without the public modifier. A positional record's members take the record's accessibility,
/// so that rule skips them; the record itself is still held to it. Reads source with MSBuildWorkspace and runs nothing.
/// </summary>
public sealed class UnusedCodeTests
{
    private const string FcitxLibrary = "FfxivImeBridge.Fcitx";
    private const string DalamudPluginInterface = "Dalamud.Plugin.IDalamudPlugin";

    /// <summary>Skipped: the protocol mirrors SCR-18 keeps every enum member, whether or not code names it.</summary>
    private const string SkipEnumMember = "enum member: the protocol mirrors SCR-18 keeps";

    /// <summary>Skipped: a [StructLayout] struct's fields are the native layout, which code reads through its size and offsets.</summary>
    private const string SkipStructLayoutField = "field of a [StructLayout] struct: the native layout";

    /// <summary>Skipped: Dalamud constructs the IDalamudPlugin entry point and calls its constructor.</summary>
    private const string SkipDalamudEntryPoint = "IDalamudPlugin entry point and its constructor: Dalamud calls them";

    /// <summary>Skipped: an override or interface implementation is called through its base type or interface.</summary>
    private const string SkipOverrideOrImplementation = "override or interface implementation: called through its base or interface";

    /// <summary>Skipped: a private constructor of an abstract type with derived types is called implicitly by each case.</summary>
    private const string SkipClosedTypeConstructor = "private constructor of a closed type: each case calls it implicitly";

    /// <summary>Skipped: the runtime calls a program's entry point, the top-level statements or a Main method, and its containing type.</summary>
    private const string SkipEntryPoint = "program entry point: the runtime calls it";

    /// <summary>Skipped: compiler-generated record members (Equals, Deconstruct, EqualityContract and the like) have no source.</summary>
    private const string SkipCompilerGenerated = "compiler-generated member: the record synthesizes it";

    [Fact]
    public async Task EveryProductionDeclarationIsNamedByProductionCode()
    {
        var code = await ProductionCode.LoadAsync();
        if (code.CompilationErrors.Count > 0)
        {
            Assert.Fail("Production code does not compile, so its references cannot be read:\n" + string.Join('\n', code.CompilationErrors.Take(20)));
        }

        var derivedTypes = DerivedTypes(code);
        var usedOutsideLibrary = UsedOutsideLibrary(code);
        var signatureUsed = SignatureUsedOutsideLibrary(code, usedOutsideLibrary);

        var findings = new List<string>();
        foreach (var (symbol, project) in code.Declared)
        {
            if (SkipRule(symbol, derivedTypes) is not null)
            {
                continue;
            }

            if (!IsNamed(code, symbol))
            {
                findings.Add($"unused: {project} {symbol.ToDisplayString()} (move it into the test project or delete it)");
                continue;
            }

            if (
                project == FcitxLibrary
                && IsExternallyVisible(symbol)
                && !IsPositionalRecordMember(symbol)
                && !IsUsedElsewhere(symbol, usedOutsideLibrary, signatureUsed)
            )
            {
                findings.Add($"internal-only: {project} {symbol.ToDisplayString()} (make it internal; the library's own code uses it)");
            }
        }

        if (findings.Count > 0)
        {
            findings.Sort(StringComparer.Ordinal);
            Assert.Fail($"{findings.Count} declaration(s) that production code does not name (tests do not count):\n" + string.Join('\n', findings));
        }
    }

    private static HashSet<string> DerivedTypes(ProductionCode code)
    {
        var derived = new HashSet<string>();
        foreach (var (symbol, _) in code.Declared)
        {
            if (symbol is INamedTypeSymbol { BaseType: { } baseType })
            {
                derived.Add(ProductionCode.Key(baseType));
            }
        }

        return derived;
    }

    /// <summary>The keys of declarations that some production project names from outside the Fcitx library.</summary>
    private static HashSet<string> UsedOutsideLibrary(ProductionCode code)
    {
        var used = new HashSet<string>();
        foreach (var (symbol, _) in code.Declared)
        {
            if (code.SitesOf(symbol).Any(site => site.ProjectName != FcitxLibrary))
            {
                used.Add(ProductionCode.Key(symbol));
            }
        }

        return used;
    }

    /// <summary>
    /// Types named in the signature of a member that some other production project uses: that project reaches them through
    /// the signature, so they count as used too, together with the types that contain them.
    /// </summary>
    private static HashSet<string> SignatureUsedOutsideLibrary(ProductionCode code, HashSet<string> usedOutsideLibrary)
    {
        var reached = new HashSet<string>();
        foreach (var (symbol, _) in code.Declared)
        {
            if (!usedOutsideLibrary.Contains(ProductionCode.Key(symbol)))
            {
                continue;
            }

            foreach (var type in SignatureTypes(symbol).SelectMany(NamedTypesIn))
            {
                reached.Add(ProductionCode.Key(type));
            }
        }

        return reached;
    }

    private static IEnumerable<ITypeSymbol> SignatureTypes(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol method => method.Parameters.Select(parameter => parameter.Type).Append(method.ReturnType),
            IPropertySymbol property => property.Parameters.Select(parameter => parameter.Type).Append(property.Type),
            IFieldSymbol field => [field.Type],
            IEventSymbol eventSymbol => [eventSymbol.Type],
            _ => [],
        };

    private static IEnumerable<ISymbol> NamedTypesIn(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return NamedTypesIn(array.ElementType);
        }

        if (type is not INamedTypeSymbol named)
        {
            return [];
        }

        var result = new List<ISymbol>();
        for (var container = named.OriginalDefinition; container is INamedTypeSymbol containing; container = containing.ContainingType)
        {
            result.Add(containing);
        }

        foreach (var argument in named.TypeArguments)
        {
            result.AddRange(NamedTypesIn(argument));
        }

        return result;
    }

    /// <summary>
    /// A type is named when a site outside its own declaration names it, or when one of its members is named: a type whose
    /// extension methods are called is named through them. A declaration does not keep itself alive: a recursive call, or a
    /// type's uses of itself, do not count.
    /// </summary>
    private static bool IsNamed(ProductionCode code, ISymbol symbol)
    {
        if (HasSiteOutside(code, symbol))
        {
            return true;
        }

        return symbol is INamedTypeSymbol type && type.GetMembers().Any(member => IsAnalyzedMember(member) && HasSiteOutside(code, member));
    }

    private static bool HasSiteOutside(ProductionCode code, ISymbol symbol) => code.SitesOf(symbol).Any(site => !InsideDeclaration(symbol, site));

    /// <summary>
    /// A primary constructor is declared by its record's header, so its declaring syntax is the whole record: the record's own
    /// uses of it count as outside uses, and only a type's declaration holds the type's own references.
    /// </summary>
    private static bool InsideDeclaration(ISymbol symbol, Site site) =>
        symbol.DeclaringSyntaxReferences.Any(reference =>
            reference.SyntaxTree == site.Tree
            && reference.Span.Contains(site.Span)
            && (symbol is INamedTypeSymbol || reference.GetSyntax() is not TypeDeclarationSyntax)
        );

    private static bool IsAnalyzedMember(ISymbol member) =>
        member switch
        {
            IMethodSymbol method => method.MethodKind
                is MethodKind.Ordinary
                    or MethodKind.Constructor
                    or MethodKind.UserDefinedOperator
                    or MethodKind.Conversion,
            IPropertySymbol or IFieldSymbol or IEventSymbol => true,
            _ => false,
        };

    /// <summary>Reached from outside the library: named there, through a used signature, or through a member of the type that is.</summary>
    private static bool IsUsedElsewhere(ISymbol symbol, HashSet<string> usedOutsideLibrary, HashSet<string> signatureUsed)
    {
        var key = ProductionCode.Key(symbol);
        if (usedOutsideLibrary.Contains(key) || signatureUsed.Contains(key))
        {
            return true;
        }

        return symbol is INamedTypeSymbol type
            && type.GetMembers()
                .Any(member =>
                    IsAnalyzedMember(member) && (usedOutsideLibrary.Contains(ProductionCode.Key(member)) || signatureUsed.Contains(ProductionCode.Key(member)))
                );
    }

    /// <summary>
    /// A property declared by a record's parameter list, or the record's primary constructor. Narrowing one needs the record's
    /// own declaration changed, which is a different change from making a member internal.
    /// </summary>
    private static bool IsPositionalRecordMember(ISymbol symbol) =>
        symbol switch
        {
            IPropertySymbol => symbol.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is ParameterSyntax),
            IMethodSymbol { MethodKind: MethodKind.Constructor } => symbol.DeclaringSyntaxReferences.Any(reference =>
                reference.GetSyntax() is TypeDeclarationSyntax
            ),
            _ => false,
        };

    private static bool IsExternallyVisible(ISymbol symbol)
    {
        for (var current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the skip rule that exempts the symbol, or null when the rules apply to it.</summary>
    private static string? SkipRule(ISymbol symbol, HashSet<string> derivedTypes)
    {
        if (symbol.IsImplicitlyDeclared)
        {
            return SkipCompilerGenerated;
        }

        if (IsEntryPoint(symbol))
        {
            return SkipEntryPoint;
        }

        if (symbol is IFieldSymbol { ContainingType: { TypeKind: TypeKind.Enum } })
        {
            return SkipEnumMember;
        }

        if (symbol is IFieldSymbol { ContainingType: { } owner } && HasStructLayout(owner))
        {
            return SkipStructLayoutField;
        }

        if (symbol is INamedTypeSymbol plugin && ImplementsDalamudPlugin(plugin))
        {
            return SkipDalamudEntryPoint;
        }

        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor, ContainingType: var containing })
        {
            if (ImplementsDalamudPlugin(containing))
            {
                return SkipDalamudEntryPoint;
            }

            if (symbol.DeclaredAccessibility == Accessibility.Private && containing.IsAbstract && derivedTypes.Contains(ProductionCode.Key(containing)))
            {
                return SkipClosedTypeConstructor;
            }
        }

        return IsOverrideOrImplementation(symbol) ? SkipOverrideOrImplementation : null;
    }

    private static bool IsEntryPoint(ISymbol symbol) =>
        symbol is IMethodSymbol { Name: "<top-level-statements-entry-point>" or "Main" or "<Main>$", IsStatic: true }
        || symbol is INamedTypeSymbol type
            && type.GetMembers().Any(member => member is IMethodSymbol { Name: "<top-level-statements-entry-point>" or "Main" or "<Main>$" });

    private static bool HasStructLayout(INamedTypeSymbol type) =>
        type.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "StructLayoutAttribute");

    private static bool ImplementsDalamudPlugin(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(@interface => @interface.ToDisplayString() == DalamudPluginInterface);

    private static bool IsOverrideOrImplementation(ISymbol symbol)
    {
        if (symbol.IsOverride)
        {
            return true;
        }

        if (symbol is INamedTypeSymbol || symbol.ContainingType is not { } owner)
        {
            return false;
        }

        return owner
            .AllInterfaces.SelectMany(@interface => @interface.GetMembers())
            .Any(interfaceMember => SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(interfaceMember), symbol));
    }
}
