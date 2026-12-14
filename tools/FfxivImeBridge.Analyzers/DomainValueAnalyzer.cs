using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0001: a parameter, property, field, local or method whose name says it
/// holds a keysym, keycode, scancode, virtual key, code-point index or byte
/// offset, but whose type is the bare <c>int</c> or <c>uint</c>. Values that share
/// a primitive and mean different things get their own types, so that swapping
/// two no longer compiles. The code fix (<see cref="DomainValueCodeFix"/>)
/// changes the declared type; <c>dotnet format analyzers</c> applies it across
/// the repository.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DomainValueAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0001";

    /// <summary>Carries the domain's type name to the code fix.</summary>
    public const string TypeNameProperty = "TypeName";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Use the domain type, not a bare number",
        messageFormat: "'{0}' holds a {1}: declare it as {1}, not {2}",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A keysym, keycode, scancode, virtual key, code-point index and byte offset are all numbers, and passing one where another is wanted compiles. Each has its own type."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            AnalyzeNode,
            SyntaxKind.Parameter,
            SyntaxKind.PropertyDeclaration,
            SyntaxKind.MethodDeclaration,
            SyntaxKind.VariableDeclaration
        );
    }

    private static void AnalyzeNode(SyntaxNodeAnalysisContext context)
    {
        var node = context.Node;
        if (node is ParameterSyntax { Type: { } parameterType } parameter)
        {
            Check(context, parameterType, parameter.Identifier.ValueText);
        }
        else if (node is PropertyDeclarationSyntax property)
        {
            Check(context, property.Type, property.Identifier.ValueText);
        }
        else if (node is MethodDeclarationSyntax method)
        {
            Check(context, method.ReturnType, method.Identifier.ValueText);
        }
        else if (node is VariableDeclarationSyntax { Type.IsVar: false } declaration && !IsConstant(declaration.Parent))
        {
            foreach (var variable in declaration.Variables)
            {
                Check(context, declaration.Type, variable.Identifier.ValueText);
            }
        }
    }

    private static string NamespaceOf(SyntaxNode node) => node.FirstAncestorOrSelf<BaseNamespaceDeclarationSyntax>()?.Name.ToString() ?? "";

    private static bool IsConstant(SyntaxNode? owner) =>
        owner switch
        {
            FieldDeclarationSyntax field => field.Modifiers.Any(SyntaxKind.ConstKeyword),
            LocalDeclarationStatementSyntax local => local.IsConst,
            _ => false,
        };

    private static void Check(SyntaxNodeAnalysisContext context, TypeSyntax type, string name)
    {
        var bare = type is NullableTypeSyntax nullable ? nullable.ElementType : type;
        if (bare is not PredefinedTypeSyntax)
            return;
        var primitive = context.SemanticModel.GetTypeInfo(bare, context.CancellationToken).Type?.SpecialType ?? SpecialType.None;
        if (DomainValues.For(name, primitive, NamespaceOf(type)) is not { } domain)
            return;

        var properties = ImmutableDictionary<string, string?>.Empty.Add(TypeNameProperty, domain.TypeName);
        context.ReportDiagnostic(Diagnostic.Create(Rule, type.GetLocation(), properties, name, domain.TypeName, bare.ToString()));
    }
}
