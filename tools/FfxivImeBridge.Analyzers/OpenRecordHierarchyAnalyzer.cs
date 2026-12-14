using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// FFIB0003: an abstract record that sealed records in the same assembly derive
/// from is a closed type: a private constructor, its cases nested in it, and an
/// abstract <c>Match</c>. Left open, a new case compiles at every consumer that
/// has a default arm, and nothing says which consumers need to handle it.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OpenRecordHierarchyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FFIB0003";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "An abstract record with sealed cases is a closed type",
        messageFormat: "'{0}' has sealed cases ({1}) but is open: {2}. Make it a closed type with a private constructor, the cases nested in it and an abstract Match ({3}).",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A closed type makes every consumer handle each case, and handle a new one.",
        customTags: WellKnownDiagnosticTags.CompilationEnd
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var cases = new ConcurrentBag<INamedTypeSymbol>();
            start.RegisterSymbolAction(
                symbolContext =>
                {
                    var type = (INamedTypeSymbol)symbolContext.Symbol;
                    if (
                        type is { IsRecord: true, IsSealed: true, BaseType: { } baseType }
                        && ClosedTypes.IsAbstractRecord(baseType)
                        && SymbolEqualityComparer.Default.Equals(baseType.ContainingAssembly, start.Compilation.Assembly)
                    )
                    {
                        cases.Add(type);
                    }
                },
                SymbolKind.NamedType
            );
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var group in cases.GroupBy(type => type.BaseType!, SymbolEqualityComparer.Default))
                {
                    var open = (INamedTypeSymbol)group.Key!;
                    var names = group.Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
                    var faults = new List<string>();
                    if (!ClosedTypes.HasOnlyPrivateConstructors(open))
                    {
                        faults.Add("its constructor is not private");
                    }
                    var outside = group
                        .Where(type => !ClosedTypes.IsNestedIn(type, open))
                        .Select(type => type.Name)
                        .OrderBy(name => name, StringComparer.Ordinal)
                        .ToList();
                    if (outside.Count > 0)
                    {
                        faults.Add($"{string.Join(", ", outside)} not nested in it");
                    }
                    if (!ClosedTypes.DeclaresAbstractMatch(open))
                    {
                        faults.Add("it has no abstract Match");
                    }
                    if (faults.Count == 0)
                    {
                        continue;
                    }
                    var location = open.Locations.FirstOrDefault(l => l.IsInSource) ?? Location.None;
                    end.ReportDiagnostic(
                        Diagnostic.Create(Rule, location, open.Name, string.Join(", ", names), string.Join("; ", faults), ClosedTypes.StandardsSource)
                    );
                }
            });
        });
    }
}
