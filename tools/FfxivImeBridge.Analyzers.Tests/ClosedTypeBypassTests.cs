using Xunit;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0002: outside a closed type's own declaration, no <c>is</c>, <c>as</c>,
/// cast, type pattern or switch arm names one of its cases. Source: the task
/// "Enforce closed types and typed-text logging in the build" and
/// CODING_STANDARDS.md's closed-type paragraph.
/// </summary>
public class ClosedTypeBypassTests
{
    private const string Plan = """
        using System;

        internal abstract record Plan
        {
            private Plan() { }

            public abstract T Match<T>(Func<Overflow, T> overflow, Func<Placed, T> placed);

            public static Plan Overflowed() => new Overflow(1);

            public bool IsOverflow => this is Overflow;

            public sealed record Overflow(int Over) : Plan
            {
                public override T Match<T>(Func<Overflow, T> overflow, Func<Placed, T> placed) => overflow(this);
            }

            public sealed record Placed : Plan
            {
                public override T Match<T>(Func<Overflow, T> overflow, Func<Placed, T> placed) => placed(this);
            }
        }

        """;

    private static Microsoft.CodeAnalysis.Testing.DiagnosticResult Bypass(int markup, string caseName) =>
        AnalyzerSamples.Error("FFIB0002", markup, caseName, "Plan", "CODING_STANDARDS.md, \"A state with fields valid only in some cases is a closed type\"");

    private static Task Consumer(string body, params Microsoft.CodeAnalysis.Testing.DiagnosticResult[] expected) =>
        AnalyzerSamples.Run<ClosedTypeBypassAnalyzer>(Plan + "class Consumer\n{\n" + body + "\n}\n", expected);

    [Fact]
    public Task An_is_test_for_a_case_outside_the_type_fails() => Consumer("bool M(Plan plan) => plan is {|#0:Plan.Overflow|};", Bypass(0, "Overflow"));

    [Fact]
    public Task An_is_test_for_a_case_inside_the_types_own_declaration_passes() => AnalyzerSamples.Run<ClosedTypeBypassAnalyzer>(Plan);

    [Fact]
    public Task An_as_a_cast_a_declaration_pattern_a_recursive_pattern_and_a_switch_arm_fail() =>
        Consumer(
            """
            object M(Plan plan)
            {
                var a = plan as {|#0:Plan.Overflow|};
                var b = ({|#1:Plan.Overflow|})plan;
                if (plan is {|#2:Plan.Overflow|} c) return c;
                if (plan is {|#3:Plan.Overflow|} { Over: 1 }) return 1;
                if (plan is not {|#4:Plan.Placed|}) return 2;
                return plan switch { {|#5:Plan.Placed|} => 3, _ => 4 };
            }
            """,
            Bypass(0, "Overflow"),
            Bypass(1, "Overflow"),
            Bypass(2, "Overflow"),
            Bypass(3, "Overflow"),
            Bypass(4, "Placed"),
            Bypass(5, "Placed")
        );

    [Fact]
    public Task A_case_after_or_in_a_switch_statement_label_fails() =>
        Consumer(
            """
            int M(Plan plan)
            {
                switch (plan)
                {
                    case {|#0:Plan.Overflow|} o: return o.Over;
                    default: return 0;
                }
            }
            """,
            Bypass(0, "Overflow")
        );

    [Fact]
    public Task Constructing_a_case_and_naming_it_in_nameof_and_Match_pass() =>
        Consumer(
            """
            Plan Make() => new Plan.Overflow(2);
            string Name() => nameof(Plan.Overflow);
            int Over(Plan plan) => plan.Match(overflow => overflow.Over, placed => 0);
            """
        );

    [Fact]
    public Task Testing_for_a_type_that_is_not_closed_passes() =>
        AnalyzerSamples.Run<ClosedTypeBypassAnalyzer>(
            """
            abstract record Open { }
            sealed record Case : Open;
            class Consumer
            {
                bool M(Open open) => open is Case;
            }
            """
        );

    [Fact]
    public Task An_abstract_record_with_a_protected_constructor_is_not_closed() =>
        AnalyzerSamples.Run<ClosedTypeBypassAnalyzer>(
            """
            using System;
            abstract record Loose
            {
                protected Loose() { }
                public abstract T Match<T>(Func<Case, T> c);
            }
            sealed record Case : Loose
            {
                public override T Match<T>(Func<Case, T> c) => c(this);
            }
            class Consumer
            {
                bool M(Loose loose) => loose is Case;
            }
            """
        );
}
