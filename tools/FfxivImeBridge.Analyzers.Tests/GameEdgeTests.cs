using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0005: a type that references Dalamud, FFXIVClientStructs, InteropGenerator or ImGui symbols carries [GameEdge]; a project
/// that declares no such attribute, like the Fcitx library, cannot reference them. Source: the task "Enforce game-edge and area
/// boundaries in the build".
/// </summary>
public class GameEdgeTests
{
    private const string Stubs = """
        namespace Dalamud.Plugin.Services { public interface IPluginLog { void Debug(string message); } }
        namespace FFXIVClientStructs.FFXIV.Client.UI { public unsafe struct UIModule { public int Value; } }
        namespace InteropGenerator.Runtime { public class Marker { } }
        namespace ImGuiNET { public class ImGui { public static void Text(string text) { } } }
        namespace Elsewhere { public class Plain { public int Value; } }

        """;

    private const string Attribute = "namespace FfxivImeBridge { internal sealed class GameEdgeAttribute : System.Attribute { } }\n";

    private static DiagnosticResult Unmarked(string type, string api, string @namespace) => AnalyzerSamples.Error("FFIB0005", 0, type, api, @namespace);

    [Theory]
    [InlineData("Dalamud.Plugin.Services.IPluginLog", "IPluginLog", "Dalamud.Plugin.Services")]
    [InlineData("InteropGenerator.Runtime.Marker", "Marker", "InteropGenerator.Runtime")]
    [InlineData("ImGuiNET.ImGui", "ImGui", "ImGuiNET")]
    public Task A_field_of_a_game_type_without_the_mark_fails(string fieldType, string api, string @namespace) =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute
                + "class Window { private readonly "
                + fieldType.Substring(0, fieldType.LastIndexOf('.') + 1)
                + "{|#0:"
                + api
                + "|} field = null!; }\n"
                + Stubs,
            Unmarked("Window", api, @namespace)
        );

    [Fact]
    public Task A_call_into_the_client_structs_without_the_mark_fails() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute + "class Reader { unsafe int Read(FFXIVClientStructs.FFXIV.Client.UI.{|#0:UIModule|}* module) => module->Value; }\n" + Stubs,
            Unmarked("Reader", "UIModule", "FFXIVClientStructs.FFXIV.Client.UI")
        );

    [Fact]
    public Task The_mark_lets_a_type_reference_the_game() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute + "[FfxivImeBridge.GameEdge] class Window { private readonly Dalamud.Plugin.Services.IPluginLog log = null!; }\n" + Stubs
        );

    [Fact]
    public Task A_project_without_the_attribute_cannot_carry_the_mark_so_any_game_reference_fails() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            "class Library { private readonly Dalamud.Plugin.Services.{|#0:IPluginLog|} log = null!; }\n" + Stubs,
            Unmarked("Library", "IPluginLog", "Dalamud.Plugin.Services")
        );

    [Fact]
    public Task A_nested_type_is_judged_by_its_top_level_type() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute
                + "class Outer { class Inner { private readonly Dalamud.Plugin.Services.{|#0:IPluginLog|} log = null!; } }\n"
                + "[FfxivImeBridge.GameEdge] class Marked { class Inner { private readonly Dalamud.Plugin.Services.IPluginLog log = null!; } }\n"
                + Stubs,
            Unmarked("Outer", "IPluginLog", "Dalamud.Plugin.Services")
        );

    [Fact]
    public Task A_var_local_of_a_game_type_counts_as_a_reference() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute
                + "[FfxivImeBridge.GameEdge] class Producer { public static Dalamud.Plugin.Services.IPluginLog Get() => null!; }\n"
                + "class Consumer { void M() { {|#0:var|} log = Producer.Get(); log.Debug(\"x\"); } }\n"
                + Stubs,
            Unmarked("Consumer", "IPluginLog", "Dalamud.Plugin.Services")
        );

    [Fact]
    public Task A_var_local_of_a_game_struct_pointer_counts_as_a_reference() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(
            Attribute
                + "[FfxivImeBridge.GameEdge] unsafe class Producer { public static FFXIVClientStructs.FFXIV.Client.UI.UIModule* Get() => null; }\n"
                + "unsafe class Consumer { void M() { {|#0:var|} module = Producer.Get(); } }\n"
                + Stubs,
            Unmarked("Consumer", "UIModule", "FFXIVClientStructs.FFXIV.Client.UI")
        );

    [Fact]
    public Task A_type_with_no_game_reference_needs_no_mark() =>
        AnalyzerSamples.Run<GameEdgeAnalyzer>(Attribute + "class Plain { private readonly Elsewhere.Plain other = null!; }\n" + Stubs);
}
