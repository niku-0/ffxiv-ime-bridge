using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0006: a reference from a type in one area to a type in another is allowed only when AreaDependencies.txt lists the edge
/// with a one-line reason. Source: the task "Enforce game-edge and area boundaries in the build", which freezes the edges the
/// code had and marks its two-way pairs as kept.
/// </summary>
public class AreaDependencyTests
{
    private const string Types = """
        namespace FfxivImeBridge { public class Shared { public int Value; } }
        namespace FfxivImeBridge.Capture { public class Gate { public int Value; } }
        namespace FfxivImeBridge.Rendering { public class Plan { public int Value; } }
        namespace FfxivImeBridge.Session { public class Link { public int Value; } }
        namespace Elsewhere { public class Plain { public int Value; } }

        """;

    private static DiagnosticResult Edge(int markup, string type, string from, string target, string to) =>
        AnalyzerSamples.Error("FFIB0006", markup, type, from, target, to);

    private static Task Run(string source, string? areas, params DiagnosticResult[] expected) =>
        AnalyzerSamples.RunWithAreas<AreaDependencyAnalyzer>(source + Types, areas, expected);

    private const string SessionToRendering = "namespace FfxivImeBridge.Session { class Client { FfxivImeBridge.Rendering.{|#0:Plan|} plan = null!; } }\n";

    [Fact]
    public Task An_unlisted_edge_fails() =>
        Run(SessionToRendering, "Session -> Capture: the client forwards keys\n", Edge(0, "Client", "Session", "Plan", "Rendering"));

    [Fact]
    public Task The_listed_edge_passes() => Run(SessionToRendering, "Session -> Rendering: the client draws a plan\n");

    [Fact]
    public Task A_one_way_edge_does_not_allow_the_edge_back() =>
        Run(
            "namespace FfxivImeBridge.Rendering { class Drawer { FfxivImeBridge.Session.{|#0:Link|} link = null!; } }\n",
            "Session -> Rendering: the client draws a plan\n",
            Edge(0, "Drawer", "Rendering", "Link", "Session")
        );

    [Fact]
    public Task A_two_way_pair_allows_both_directions() =>
        Run(
            "namespace FfxivImeBridge.Rendering { class Drawer { FfxivImeBridge.Session.Link link = null!; } }\n"
                + SessionToRendering.Replace("{|#0:", "").Replace("|}", ""),
            "Session <-> Rendering: kept on purpose\n"
        );

    [Fact]
    public Task The_root_namespace_is_the_area_Root() =>
        Run(
            "namespace FfxivImeBridge { class Bridge { FfxivImeBridge.Capture.{|#0:Gate|} gate = null!; } }\n",
            "Capture -> Root: the gate reads shared types\n",
            Edge(0, "Bridge", "Root", "Gate", "Capture")
        );

    [Fact]
    public Task A_reference_inside_one_area_and_to_other_namespaces_passes() =>
        Run(
            "namespace FfxivImeBridge.Session { class Client { Link link = null!; Elsewhere.Plain plain = null!; System.Text.StringBuilder text = null!; } }\n",
            "# nothing is listed\n"
        );

    [Fact]
    public Task A_member_access_and_a_nested_type_count_as_references_from_the_top_level_type() =>
        Run(
            "namespace FfxivImeBridge.Session { class Client { class Inner { int M() => FfxivImeBridge.Rendering.{|#0:Plan|}.Equals(null, null) ? 1 : 0; } } }\n",
            "Session -> Capture: unrelated\n",
            Edge(0, "Client", "Session", "Plan", "Rendering")
        );

    [Fact]
    public Task The_GameEdge_mark_is_not_a_dependency_on_the_area_that_declares_it() =>
        Run(
            "namespace FfxivImeBridge { internal sealed class GameEdgeAttribute : System.Attribute { } }\n"
                + "namespace FfxivImeBridge.Session { [FfxivImeBridge.GameEdge] class Client { } }\n",
            "# nothing is listed\n"
        );

    [Fact]
    public Task Each_referenced_type_is_reported_once_per_declaring_type() =>
        Run(
            "namespace FfxivImeBridge.Session { class Client { FfxivImeBridge.Rendering.{|#0:Plan|} a = null!; FfxivImeBridge.Rendering.Plan b = null!; } }\n",
            "Session -> Capture: unrelated\n",
            Edge(0, "Client", "Session", "Plan", "Rendering")
        );

    [Fact]
    public Task A_missing_file_fails_the_build() =>
        Run(
            "namespace FfxivImeBridge.Session { class Client { FfxivImeBridge.Session.Link link = null!; } }\n",
            null,
            new DiagnosticResult("FFIB0006", Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithArguments(
                "add it as an AdditionalFiles item; it lists every allowed edge between areas"
            )
        );

    [Theory]
    [InlineData("Session -> Rendering\n", "an edge needs a one-line reason after a colon")]
    [InlineData("Session -> Rendering:   \n", "an edge needs a one-line reason after a colon")]
    [InlineData("Session Rendering: why\n", "write 'From -> To: reason' or 'A <-> B: reason'")]
    [InlineData("Session -> : why\n", "write 'From -> To: reason' or 'A <-> B: reason'")]
    public Task A_malformed_line_fails_the_build(string line, string problem) =>
        Run(
            "namespace FfxivImeBridge.Session { class Client { } }\n",
            line,
            new DiagnosticResult("FFIB0006", Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                .WithSpan("AreaDependencies.txt", 1, 1, 1, line.TrimEnd('\n').Length + 1)
                .WithArguments(problem)
        );
}
