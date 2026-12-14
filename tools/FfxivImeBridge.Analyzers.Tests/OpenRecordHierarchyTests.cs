using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0003: an abstract record that sealed records in the same assembly derive
/// from is a closed type: a private constructor, the cases nested in it, an
/// abstract Match. Source: the task "Enforce closed types and typed-text logging
/// in the build" and CODING_STANDARDS.md's closed-type paragraph.
/// </summary>
public class OpenRecordHierarchyTests
{
    private static Microsoft.CodeAnalysis.Testing.DiagnosticResult Open(string name, string cases, string faults) =>
        AnalyzerSamples.Error("FFIB0003", 0, name, cases, faults, "CODING_STANDARDS.md, \"A state with fields valid only in some cases is a closed type\"");

    [Fact]
    public Task An_abstract_record_with_two_sealed_cases_and_a_public_constructor_fails() =>
        AnalyzerSamples.Run<OpenRecordHierarchyAnalyzer>(
            """
            using System;
            abstract record {|#0:Shape|}
            {
                public Shape() { }
                public abstract T Match<T>(Func<Circle, T> circle, Func<Square, T> square);
                public sealed record Circle : Shape
                {
                    public override T Match<T>(Func<Circle, T> circle, Func<Square, T> square) => circle(this);
                }
                public sealed record Square : Shape
                {
                    public override T Match<T>(Func<Circle, T> circle, Func<Square, T> square) => square(this);
                }
            }
            """,
            Open("Shape", "Circle, Square", "its constructor is not private")
        );

    [Fact]
    public Task Cases_declared_beside_the_record_and_no_Match_fail_with_each_fault_named() =>
        AnalyzerSamples.Run<OpenRecordHierarchyAnalyzer>(
            """
            abstract record {|#0:Op|};
            sealed record Fill : Op;
            sealed record Line : Op;
            """,
            Open("Op", "Fill, Line", "its constructor is not private; Fill, Line not nested in it; it has no abstract Match")
        );

    [Fact]
    public Task A_closed_type_with_nested_sealed_cases_passes() =>
        AnalyzerSamples.Run<OpenRecordHierarchyAnalyzer>(
            """
            using System;
            abstract record Shape
            {
                private Shape() { }
                public abstract T Match<T>(Func<Circle, T> circle);
                public sealed record Circle : Shape
                {
                    public override T Match<T>(Func<Circle, T> circle) => circle(this);
                }
            }
            """
        );

    [Fact]
    public Task A_nested_layer_that_inherits_the_abstract_Match_passes() =>
        AnalyzerSamples.Run<OpenRecordHierarchyAnalyzer>(
            """
            using System;
            abstract record Decision
            {
                private Decision() { }
                public abstract T Match<T>(Func<Keyboard.Asked, T> asked);
                public abstract record Keyboard : Decision
                {
                    private Keyboard() { }
                    public sealed record Asked : Keyboard
                    {
                        public override T Match<T>(Func<Keyboard.Asked, T> asked) => asked(this);
                    }
                }
            }
            """
        );

    [Fact]
    public Task An_abstract_record_with_no_sealed_case_in_the_assembly_passes() =>
        AnalyzerSamples.Run<OpenRecordHierarchyAnalyzer>(
            """
            abstract record Base;
            record Unsealed : Base;
            """
        );
}
