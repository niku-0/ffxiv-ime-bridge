using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>Runs one analyzer over a sample and compares its diagnostics with the markup in the source.</summary>
internal static class AnalyzerSamples
{
    public static Task Run<TAnalyzer>(string source, params DiagnosticResult[] expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier> { TestCode = source, ReferenceAssemblies = ReferenceAssemblies.Net.Net80 };
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    /// <summary>As <see cref="Run{TAnalyzer}(string, DiagnosticResult[])"/>, with AreaDependencies.txt given to the analyzer as an AdditionalFiles item.</summary>
    public static Task RunWithAreas<TAnalyzer>(string source, string? areaDependencies, params DiagnosticResult[] expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier> { TestCode = source, ReferenceAssemblies = ReferenceAssemblies.Net.Net80 };
        if (areaDependencies is not null)
            test.TestState.AdditionalFiles.Add(("AreaDependencies.txt", areaDependencies));
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    public static DiagnosticResult Error(string id, int markup, params object[] arguments) =>
        new DiagnosticResult(id, Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithLocation(markup).WithArguments(arguments);
}
