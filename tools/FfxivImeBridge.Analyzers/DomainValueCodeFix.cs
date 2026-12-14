using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// Rewrites the declared type of an FFIB0001 declaration to its domain type,
/// keeping a <c>?</c> and the surrounding trivia. It edits the type's syntax node,
/// so a name that merely contains the text is never touched. What the new type
/// breaks elsewhere is the compiler's to report. The <c>using</c> is added here,
/// not by the simplifier: the simplifier shortens the qualified name to a partly
/// qualified <c>Fcitx.KeySym</c> instead of importing the namespace.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DomainValueCodeFix)), Shared]
public sealed class DomainValueCodeFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(DomainValueAnalyzer.DiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics.First();
        if (!diagnostic.Properties.TryGetValue(DomainValueAnalyzer.TypeNameProperty, out var typeName) || typeName is null)
            return;
        var domain = DomainValues.All.FirstOrDefault(d => d.TypeName == typeName);
        if (domain is null)
            return;

        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not TypeSyntax type)
            return;

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Declare as its domain type",
                createChangedDocument: ct => ReplaceTypeAsync(context.Document, type, domain, ct),
                equivalenceKey: DomainValueAnalyzer.DiagnosticId
            ),
            diagnostic
        );
    }

    private static async Task<Document> ReplaceTypeAsync(Document document, TypeSyntax type, DomainValue domain, CancellationToken ct)
    {
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        if (root is null)
            return document;

        var domainType = SyntaxFactory.IdentifierName(domain.TypeName);
        var replacement = type is NullableTypeSyntax nullable
            ? (TypeSyntax)nullable.WithElementType(domainType.WithTriviaFrom(nullable.ElementType))
            : domainType.WithTriviaFrom(type);
        var edited = root.ReplaceNode(type, replacement);

        if (root is CompilationUnitSyntax unit && NeedsUsing(type, unit, domain.TypeNamespace))
        {
            edited = ((CompilationUnitSyntax)edited).AddUsings(
                SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(domain.TypeNamespace)).WithTrailingTrivia(SyntaxFactory.EndOfLine("\n"))
            );
        }

        return document.WithSyntaxRoot(edited);
    }

    /// <summary>True when the declaration sees the domain type only through a namespace it does not yet import.</summary>
    private static bool NeedsUsing(SyntaxNode declaration, CompilationUnitSyntax unit, string typeNamespace)
    {
        var declaredIn = declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString() ?? "";
        var sees = declaredIn == typeNamespace || declaredIn.StartsWith(typeNamespace + ".", StringComparison.Ordinal);
        return !sees && !unit.Usings.Any(u => u.Alias is null && u.Name?.ToString() == typeNamespace);
    }
}
