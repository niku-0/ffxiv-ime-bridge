using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// Every code fix for one diagnostic id registers the same title and equivalence key. dotnet format applies the fixes whose
/// key and title match the first one it finds, so a fix that differs is applied alone or not at all. An id with a fix needs a
/// sample here that triggers it; the check reads what each fix registers for that sample.
/// </summary>
public class CodeFixAgreementTests
{
    private static readonly Dictionary<string, Sample> Samples = new()
    {
        [DomainValueAnalyzer.DiagnosticId] = new Sample(
            new DomainValueAnalyzer(),
            """
            namespace FfxivImeBridge.Capture
            {
                class C
                {
                    void M(uint keySym) { }
                }
            }
            """
        ),
    };

    [Fact]
    public async Task Every_code_fix_for_one_diagnostic_id_registers_one_title_and_equivalence_key()
    {
        var findings = await Disagreements(CodeFixProviders(), Samples);

        if (findings.Count > 0)
            Assert.Fail($"{findings.Count} diagnostic id(s) whose code fixes disagree:\n" + string.Join('\n', findings));
    }

    [Theory]
    [InlineData("Declare it differently", DomainValueAnalyzer.DiagnosticId)]
    [InlineData("Declare as its domain type", "another-key")]
    public async Task A_second_fix_for_the_same_id_with_another_title_or_key_is_reported(string title, string key)
    {
        var findings = await Disagreements([new DomainValueCodeFix(), new RegistersOne(title, key)], Samples);

        Assert.Single(findings);
    }

    /// <summary>The ids whose fixes register more than one title and key between them, and the ones no sample triggers.</summary>
    private static async Task<List<string>> Disagreements(IEnumerable<CodeFixProvider> providers, IReadOnlyDictionary<string, Sample> samples)
    {
        var findings = new List<string>();
        var registered = new Dictionary<string, HashSet<(string Title, string? Key)>>();
        foreach (var provider in providers)
        {
            foreach (var id in provider.FixableDiagnosticIds)
            {
                if (!samples.TryGetValue(id, out var sample))
                {
                    findings.Add($"{id}: no sample in CodeFixAgreementTests triggers it, so its fixes cannot be compared");
                    continue;
                }

                if (!registered.TryGetValue(id, out var seen))
                    registered[id] = seen = [];
                seen.UnionWith(await RegisteredBy(provider, id, sample));
            }
        }

        foreach (var (id, seen) in registered.Where(entry => entry.Value.Count > 1))
            findings.Add($"{id}: " + string.Join(", ", seen.Select(s => $"'{s.Title}' / '{s.Key}'")));

        return findings;
    }

    private static async Task<IReadOnlyList<(string Title, string? Key)>> RegisteredBy(CodeFixProvider provider, string id, Sample sample)
    {
        var (document, diagnostics) = await Analyze(sample);
        var found = new List<(string Title, string? Key)>();
        foreach (var diagnostic in diagnostics.Where(d => d.Id == id))
        {
            var context = new CodeFixContext(document, diagnostic, (action, _) => found.Add((action.Title, action.EquivalenceKey)), CancellationToken.None);
            await provider.RegisterCodeFixesAsync(context);
        }

        return found;
    }

    private static async Task<(Document Document, ImmutableArray<Diagnostic> Diagnostics)> Analyze(Sample sample)
    {
        var references = await ReferenceAssemblies.Net.Net80.ResolveAsync(LanguageNames.CSharp, CancellationToken.None);
        var project = new AdhocWorkspace()
            .AddProject("Sample", LanguageNames.CSharp)
            .WithMetadataReferences(references)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var document = project.AddDocument("Sample.cs", SourceText.From(sample.Source));
        var compilation = await document.Project.GetCompilationAsync() ?? throw new InvalidOperationException("No compilation for the sample.");
        var diagnostics = await compilation.WithAnalyzers([sample.Analyzer]).GetAnalyzerDiagnosticsAsync();
        return (document, diagnostics);
    }

    private static IEnumerable<CodeFixProvider> CodeFixProviders() =>
        typeof(DomainValueCodeFix)
            .Assembly.GetTypes()
            .Where(type =>
                type.IsSubclassOf(typeof(CodeFixProvider)) && !type.IsAbstract && type.GetCustomAttribute<ExportCodeFixProviderAttribute>() is not null
            )
            .Select(type => (CodeFixProvider)Activator.CreateInstance(type)!);

    private sealed record Sample(DiagnosticAnalyzer Analyzer, string Source);

    /// <summary>A fix that registers one given title and key for FFIB0001, to stand in for a second fix that disagrees.</summary>
    private sealed class RegistersOne(string title, string key) : CodeFixProvider
    {
        public override ImmutableArray<string> FixableDiagnosticIds => [DomainValueAnalyzer.DiagnosticId];

        public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

        public override Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            context.RegisterCodeFix(CodeAction.Create(title, ct => Task.FromResult(context.Document), key), context.Diagnostics);
            return Task.CompletedTask;
        }
    }
}
