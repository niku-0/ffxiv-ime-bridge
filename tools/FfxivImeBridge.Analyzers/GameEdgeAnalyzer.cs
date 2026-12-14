using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0005: a type that references Dalamud, FFXIVClientStructs, InteropGenerator or ImGui symbols carries <c>[GameEdge]</c>,
/// so the types that host tests cannot build are the marked ones. A project that declares no <c>GameEdgeAttribute</c>, such
/// as the Fcitx library, has no way to carry it, so any game reference there fails.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GameEdgeAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0005";
    public const string AttributeName = "GameEdgeAttribute";

    private static readonly string[] GameRoots = { "Dalamud", "FFXIVClientStructs", "InteropGenerator", "ImGui", "ImGuiNET" };

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "A type that references the game carries [GameEdge]",
        messageFormat: "'{0}' references the game API '{1}' ({2}) and needs [GameEdge], an internal attribute of the plugin; move the game access into a [GameEdge] type, or into the plugin if this is the Fcitx library (docs/agents/codemods.md)",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Host tests cannot build a type that references the game, so those types are marked and the rest stay testable."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSemanticModelAction(AnalyzeTree);
    }

    private static void AnalyzeTree(SemanticModelAnalysisContext context)
    {
        var model = context.SemanticModel;
        foreach (var declaration in TypeReferences.TopLevelTypes(model.SyntaxTree.GetRoot(context.CancellationToken)))
        {
            var declared = model.GetDeclaredSymbol(declaration, context.CancellationToken) as INamedTypeSymbol;
            if (declared is null || declared.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == AttributeName))
                continue;

            foreach (var (node, type) in TypeReferences.In(declaration, model, context.CancellationToken))
            {
                if (!IsGame(type))
                    continue;

                context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), declared.Name, type.Name, type.ContainingNamespace.ToDisplayString()));
                break;
            }
        }
    }

    private static bool IsGame(INamedTypeSymbol type)
    {
        var root = type.ContainingNamespace;
        while (root is { ContainingNamespace.IsGlobalNamespace: false })
            root = root.ContainingNamespace;
        return root is not null && GameRoots.Contains(root.Name);
    }
}
