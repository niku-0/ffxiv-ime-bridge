using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0004: the result of <c>UserText.Reveal()</c> reaches an
/// <c>IPluginLog</c> method other than <c>Debug</c> or <c>Verbose</c>, as an
/// argument, in an interpolation hole or in a concatenation. <c>dalamud.log</c>
/// is a file users upload to support channels; the typed text may be there only
/// in lines that are off by default. A value computed from it, such as a length,
/// is not the text and passes.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TypedTextLogAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0004";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Typed text goes to the log only at Debug or Verbose",
        messageFormat: "The typed text from Reveal() is passed to IPluginLog.{0}: log it with Debug or Verbose, or log a value computed from it, such as its byte count (the UserText doc comment, src/FfxivImeBridge/UserText.cs, and CODING_STANDARDS.md)",
        category: "Privacy",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "dalamud.log is uploaded to support channels, and the lines above Debug are on for everyone."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method || !IsLogMethodAboveDebug(method))
            return;

        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            foreach (var reveal in RevealsIn(argument.Expression, context))
                context.ReportDiagnostic(Diagnostic.Create(Rule, reveal.GetLocation(), method.Name));
        }
    }

    private static bool IsLogMethodAboveDebug(IMethodSymbol method) =>
        method.Name is not ("Debug" or "Verbose") && (IsPluginLog(method.ContainingType) || method.ContainingType.AllInterfaces.Any(IsPluginLog));

    private static bool IsPluginLog(INamedTypeSymbol type) =>
        type is { Name: "IPluginLog", ContainingNamespace: { Name: "Services", ContainingNamespace.Name: "Plugin" } };

    /// <summary>Follows only the shapes that keep the text itself: a hole, an operand of +, a branch, parentheses.</summary>
    private static IEnumerable<ExpressionSyntax> RevealsIn(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return RevealsIn(parenthesized.Expression, context);
            case InterpolatedStringExpressionSyntax interpolated:
                return interpolated.Contents.OfType<InterpolationSyntax>().SelectMany(hole => RevealsIn(hole.Expression, context));
            case BinaryExpressionSyntax binary when binary.Kind() is SyntaxKind.AddExpression or SyntaxKind.CoalesceExpression:
                return RevealsIn(binary.Left, context).Concat(RevealsIn(binary.Right, context));
            case ConditionalExpressionSyntax conditional:
                return RevealsIn(conditional.WhenTrue, context).Concat(RevealsIn(conditional.WhenFalse, context));
            case InvocationExpressionSyntax invocation when IsReveal(invocation, context):
                return new[] { invocation };
            default:
                return Enumerable.Empty<ExpressionSyntax>();
        }
    }

    private static bool IsReveal(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context) =>
        context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol
            is IMethodSymbol { Name: "Reveal", ContainingType: { Name: "UserText" } };
}
