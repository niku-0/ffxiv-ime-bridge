using Microsoft.CodeAnalysis;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// What FFIB0002 and FFIB0003 mean by a closed type: an abstract record whose
/// declared constructors are all private and which declares an abstract
/// <c>Match</c>. Only the type's own declaration can derive from it, so
/// <c>Match</c> is the one way for a consumer to tell the cases apart.
/// </summary>
internal static class ClosedTypes
{
    public const string StandardsSource = "CODING_STANDARDS.md, \"A state with fields valid only in some cases is a closed type\"";

    public static bool IsAbstractRecord(INamedTypeSymbol type) => type is { IsRecord: true, IsAbstract: true, TypeKind: TypeKind.Class };

    public static bool HasOnlyPrivateConstructors(INamedTypeSymbol type)
    {
        // Implicit constructors (the default and the record's copy constructor) are protected and are not the author's choice.
        var declared = type.InstanceConstructors.Where(constructor => !constructor.IsImplicitlyDeclared).ToList();
        return declared.Count > 0 && declared.All(constructor => constructor.DeclaredAccessibility == Accessibility.Private);
    }

    /// <summary>
    /// The type declares an abstract <c>Match</c>, or inherits one that it leaves abstract: a nested layer such as
    /// <c>GateDecision.Keyboard</c> narrows the cases without repeating the method.
    /// </summary>
    public static bool DeclaresAbstractMatch(INamedTypeSymbol type)
    {
        var below = new List<INamedTypeSymbol>();
        for (var level = type; level is not null; level = level.BaseType)
        {
            below.Add(level);
            foreach (var match in level.GetMembers("Match").OfType<IMethodSymbol>().Where(method => method.IsAbstract))
            {
                var implemented = below.Any(candidate =>
                    candidate
                        .GetMembers("Match")
                        .OfType<IMethodSymbol>()
                        .Any(other => SymbolEqualityComparer.Default.Equals(other.OverriddenMethod?.OriginalDefinition, match.OriginalDefinition))
                );
                if (!implemented)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static bool IsClosed(INamedTypeSymbol type) => IsAbstractRecord(type) && HasOnlyPrivateConstructors(type) && DeclaresAbstractMatch(type);

    /// <summary>Every closed type that <paramref name="type"/> derives from, nearest first.</summary>
    public static IEnumerable<INamedTypeSymbol> ClosedAncestors(INamedTypeSymbol type)
    {
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (IsClosed(baseType))
                yield return baseType;
        }
    }

    public static bool IsDeclaredWithin(SyntaxNode node, INamedTypeSymbol container) =>
        container.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree == node.SyntaxTree && reference.Span.Contains(node.Span));

    public static bool IsNestedIn(INamedTypeSymbol type, INamedTypeSymbol container)
    {
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(outer, container))
                return true;
        }
        return false;
    }
}
