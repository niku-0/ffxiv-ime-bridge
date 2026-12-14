using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0002: outside a closed type's own declaration, no <c>is</c>, <c>as</c>,
/// cast, type pattern or switch arm names one of its cases. A consumer that
/// tests for a case compiles when a case is added or removed; one that calls
/// <c>Match</c> does not. <c>nameof</c> and constructing a case are not a test
/// for it and stay allowed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClosedTypeBypassAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0002";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Call Match instead of testing for a case of a closed type",
        messageFormat: "'{0}' is a case of the closed type '{1}': call {1}.Match with one function per case instead of testing for it ({2})",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Adding or removing a case of a closed type must break the build at every consumer, and only Match does that."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            AnalyzeNode,
            SyntaxKind.IsExpression,
            SyntaxKind.AsExpression,
            SyntaxKind.CastExpression,
            SyntaxKind.DeclarationPattern,
            SyntaxKind.TypePattern,
            SyntaxKind.RecursivePattern,
            SyntaxKind.ConstantPattern
        );
    }

    private static void AnalyzeNode(SyntaxNodeAnalysisContext context)
    {
        var named = context.Node switch
        {
            BinaryExpressionSyntax binary => binary.Right,
            CastExpressionSyntax cast => cast.Type,
            DeclarationPatternSyntax declaration => declaration.Type,
            TypePatternSyntax typePattern => typePattern.Type,
            RecursivePatternSyntax recursive => recursive.Type,
            ConstantPatternSyntax constant => constant.Expression,
            _ => (ExpressionSyntax?)null,
        };
        if (named is null)
            return;

        var model = context.SemanticModel;
        var type = (model.GetSymbolInfo(named, context.CancellationToken).Symbol as INamedTypeSymbol)
            ?? model.GetTypeInfo(named, context.CancellationToken).Type as INamedTypeSymbol;
        if (type is null || context.Node is ConstantPatternSyntax && model.GetSymbolInfo(named, context.CancellationToken).Symbol is not INamedTypeSymbol)
            return;

        foreach (var closed in ClosedTypes.ClosedAncestors(type))
        {
            if (!ClosedTypes.IsDeclaredWithin(context.Node, closed))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, named.GetLocation(), type.Name, closed.Name, ClosedTypes.StandardsSource));
                return;
            }
        }
    }
}
