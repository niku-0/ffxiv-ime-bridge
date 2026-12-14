using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0006: a reference from a type in one area to a type in another is allowed only when AreaDependencies.txt, an
/// AdditionalFiles item, lists that edge with a one-line reason. An area is a namespace below FfxivImeBridge, so the plugin's
/// are Root, Capture, NativeWrite, Rendering and Session, and the library's are Fcitx and Fcitx.Diagnostics. A broken or
/// missing file fails the build too, since an empty list would otherwise fail every reference one by one. The <c>[GameEdge]</c>
/// mark is not a dependency on the area that declares it.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AreaDependencyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0006";

    private static readonly DiagnosticDescriptor Edge = new(
        DiagnosticId,
        title: "A reference between areas is listed in AreaDependencies.txt",
        messageFormat: "'{0}' in area {1} references '{2}' in area {3}, and AreaDependencies.txt lists no '{1} -> {3}' edge: move the type, or add the edge with a one-line reason",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each dependency between areas is a decision written with its reason, so a new one is never made by accident."
    );

    private static readonly DiagnosticDescriptor FileRule = new(
        DiagnosticId,
        title: "AreaDependencies.txt is present and well formed",
        messageFormat: "AreaDependencies.txt: {0}",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Edge, FileRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext start)
    {
        var file = start.Options.AdditionalFiles.FirstOrDefault(candidate => Path.GetFileName(candidate.Path) == AreaDependencies.FileName);
        if (file is null)
        {
            start.RegisterCompilationEndAction(end =>
                end.ReportDiagnostic(Diagnostic.Create(FileRule, Location.None, "add it as an AdditionalFiles item; it lists every allowed edge between areas"))
            );
            return;
        }

        var dependencies = AreaDependencies.Parse(file, start.CancellationToken);
        start.RegisterCompilationEndAction(end =>
        {
            foreach (var (where, problem) in dependencies.Problems)
                end.ReportDiagnostic(Diagnostic.Create(FileRule, where, problem));
        });
        start.RegisterSemanticModelAction(context => AnalyzeTree(context, dependencies));
    }

    private static void AnalyzeTree(SemanticModelAnalysisContext context, AreaDependencies dependencies)
    {
        var model = context.SemanticModel;
        foreach (var declaration in TypeReferences.TopLevelTypes(model.SyntaxTree.GetRoot(context.CancellationToken)))
        {
            var declared = model.GetDeclaredSymbol(declaration, context.CancellationToken) as INamedTypeSymbol;
            var from = declared is null ? null : AreaDependencies.AreaOf(TypeReferences.Namespace(declared));
            if (declared is null || from is null)
                continue;

            var reported = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var (node, type) in TypeReferences.In(declaration, model, context.CancellationToken))
            {
                var to = AreaDependencies.AreaOf(TypeReferences.Namespace(type));
                if (to is null || to == from || type.Name == GameEdgeAnalyzer.AttributeName || dependencies.Allows(from, to) || !reported.Add(type))
                    continue;

                context.ReportDiagnostic(Diagnostic.Create(Edge, node.GetLocation(), declared.Name, from, type.Name, to));
            }
        }
    }
}
