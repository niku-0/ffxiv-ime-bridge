using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0004: a UserText.Reveal() result passed to an IPluginLog method other than
/// Debug or Verbose, directly, in an interpolation hole or in a concatenation.
/// Source: the task "Enforce closed types and typed-text logging in the build" and
/// the UserText doc comment.
/// </summary>
public class TypedTextLogTests
{
    private const string Stubs = """
        namespace Dalamud.Plugin.Services
        {
            public interface IPluginLog
            {
                void Verbose(string template, params object[] values);
                void Debug(string template, params object[] values);
                void Information(string template, params object[] values);
                void Warning(string template, params object[] values);
                void Error(string template, params object[] values);
            }
        }

        namespace FfxivImeBridge
        {
            public readonly struct UserText
            {
                public int Length => 0;
                public string Reveal() => "";
            }
        }

        """;

    private const string Usings = "using Dalamud.Plugin.Services;\nusing FfxivImeBridge;\n";

    private static Task Run(string body, params Microsoft.CodeAnalysis.Testing.DiagnosticResult[] expected) =>
        AnalyzerSamples.Run<TypedTextLogAnalyzer>(
            Usings + "class C\n{\n    void M(IPluginLog log, UserText text, string other)\n    {\n" + body + "\n    }\n}\n" + Stubs,
            expected
        );

    private static Microsoft.CodeAnalysis.Testing.DiagnosticResult Leak(int markup, string method) => AnalyzerSamples.Error("FFIB0004", markup, method);

    [Fact]
    public Task Information_with_Reveal_as_an_argument_fails() => Run("log.Information(\"typed {Text}\", {|#0:text.Reveal()|});", Leak(0, "Information"));

    [Theory]
    [InlineData("Warning")]
    [InlineData("Error")]
    public Task Other_levels_above_Debug_fail_too(string level) => Run($"log.{level}(\"typed {{Text}}\", {{|#0:text.Reveal()|}});", Leak(0, level));

    [Fact]
    public Task Reveal_in_an_interpolation_hole_fails() => Run("log.Information($\"typed {{|#0:text.Reveal()|}} done\");", Leak(0, "Information"));

    [Fact]
    public Task Reveal_in_a_concatenation_fails() => Run("log.Warning(\"typed \" + ({|#0:text.Reveal()|} + other));", Leak(0, "Warning"));

    [Fact]
    public Task Debug_and_Verbose_may_log_the_text() => Run("log.Debug(\"typed {Text}\", text.Reveal());\nlog.Verbose($\"typed {text.Reveal()}\");");

    [Fact]
    public Task A_value_computed_from_Reveal_passes() =>
        Run("log.Information(\"typed {Bytes} bytes\", System.Text.Encoding.UTF8.GetByteCount(text.Reveal()));\nlog.Information($\"{text.Reveal().Length}\");");

    [Fact]
    public Task UserText_itself_passes_because_its_ToString_prints_only_the_length() =>
        Run("log.Information(\"typed {Text}\", text);\nlog.Information($\"{text}\");");

    [Fact]
    public Task Reveal_outside_a_log_call_passes() => Run("var s = text.Reveal();\nSystem.Console.WriteLine(s);");
}
