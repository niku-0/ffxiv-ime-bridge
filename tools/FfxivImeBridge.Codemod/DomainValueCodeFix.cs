using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace FfxivImeBridge.Codemod;

/// <summary>
/// Rewrites the declared type of an FFIB0001 declaration to its domain type,
/// keeping a <c>?</c> and the surrounding trivia. It edits the type's syntax node
/// and adds the <c>using</c> through the simplifier, so a name that merely
/// contains the text is never touched. What the new type breaks elsewhere is
/// the compiler's to report.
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

        TypeSyntax domainType = SyntaxFactory
            .ParseTypeName("global::" + domain.FullName)
            .WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);
        var replacement = type is NullableTypeSyntax nullable
            ? (TypeSyntax)nullable.WithElementType(domainType.WithTriviaFrom(nullable.ElementType))
            : domainType.WithTriviaFrom(type);

        return document.WithSyntaxRoot(root.ReplaceNode(type, replacement));
    }
}
