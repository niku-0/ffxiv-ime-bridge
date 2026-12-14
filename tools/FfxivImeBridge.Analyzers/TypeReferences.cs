using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// What FFIB0005 and FFIB0006 mean by "a type references another type": inside one top-level type declaration, a simple name
/// that binds to a type or to a member of one. Nested types count as part of their top-level type. A name's own type counts
/// too for a field, property, local or parameter, so a <c>var</c> local of a game type is a reference.
/// </summary>
internal static class TypeReferences
{
    public static IEnumerable<MemberDeclarationSyntax> TopLevelTypes(SyntaxNode root) =>
        root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<MemberDeclarationSyntax>()
            .Where(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);

    public static IEnumerable<(SyntaxNode Node, INamedTypeSymbol Type)> In(MemberDeclarationSyntax declaration, SemanticModel model, CancellationToken token)
    {
        foreach (var node in declaration.DescendantNodes().Where(node => node is IdentifierNameSyntax or GenericNameSyntax))
        {
            var symbol = model.GetSymbolInfo(node, token).Symbol;
            if (symbol is null)
                continue;

            var seen = new List<INamedTypeSymbol>();
            Add(seen, symbol as ITypeSymbol ?? symbol.ContainingType);
            Add(seen, TypeOf(symbol));
            foreach (var type in seen)
                yield return (node, type);
        }
    }

    public static INamedTypeSymbol TopLevel(INamedTypeSymbol type)
    {
        while (type.ContainingType is not null)
            type = type.ContainingType;
        return type;
    }

    private static ITypeSymbol? TypeOf(ISymbol symbol) =>
        symbol switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol property => property.Type,
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            _ => null,
        };

    private static void Add(List<INamedTypeSymbol> into, ITypeSymbol? type)
    {
        // Pointers are how the plugin reaches the client structs, so a pointer to a game struct is a reference to it.
        while (type is IArrayTypeSymbol or IPointerTypeSymbol)
            type = type is IArrayTypeSymbol array ? array.ElementType : ((IPointerTypeSymbol)type).PointedAtType;
        if (type is not INamedTypeSymbol named)
            return;

        into.Add(TopLevel(named.OriginalDefinition));
        foreach (var argument in named.TypeArguments)
            Add(into, argument);
    }

    public static string Namespace(INamedTypeSymbol type) => type.ContainingNamespace.ToDisplayString();
}
