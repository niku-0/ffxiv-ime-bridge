using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using Verify = Microsoft.CodeAnalysis.CSharp.Testing.CSharpCodeFixVerifier<
    FfxivImeBridge.Analyzers.DomainValueAnalyzer,
    FfxivImeBridge.Analyzers.DomainValueCodeFix,
    Microsoft.CodeAnalysis.Testing.DefaultVerifier
>;

namespace FfxivImeBridge.Analyzers.Tests;

/// <summary>
/// FFIB0001 and its code fix: a declaration that names a keysym, keycode,
/// scancode, virtual key, code-point index or byte offset but is typed as the
/// bare number is rewritten to the domain type, and nothing else is.
/// </summary>
public class DomainValueCodeFixTests
{
    // Stand-ins for the real types: the fix edits syntax and names the type, so it needs only that they exist.
    private const string Types = """
        namespace FfxivImeBridge.Fcitx
        {
            public readonly struct KeySym { }
            public readonly struct KeyCode { }
            public readonly struct ScanCode { }
        }

        namespace FfxivImeBridge.NativeWrite
        {
            public readonly struct CodePointIndex { }
            public readonly struct ByteOffset { }
        }

        namespace FfxivImeBridge.Capture
        {
            public readonly struct VirtualKey { }
        }
        """;

    private static async Task Run(string source, string fixedSource, params DiagnosticResult[] expected)
    {
        var test = new CSharpCodeFixTest<DomainValueAnalyzer, DomainValueCodeFix, DefaultVerifier>
        {
            TestState = { Sources = { source, Types } },
            FixedState = { Sources = { fixedSource, Types } },
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.ExpectedDiagnostics.AddRange(expected);
        await test.RunAsync();
    }

    private static DiagnosticResult Flag(int line, int column, string name, string domain, string primitive) =>
        Verify.Diagnostic(DomainValueAnalyzer.DiagnosticId).WithLocation(line, column).WithArguments(name, domain, primitive);

    [Fact]
    public async Task A_uint_that_holds_a_keysym_becomes_a_KeySym_and_a_uint_that_holds_a_keycode_a_KeyCode()
    {
        // Both are uint: the declared name is what tells them apart.
        await Run(
            """
            namespace FfxivImeBridge.Capture
            {
                class C
                {
                    void M(uint keySym, uint keyCode) { }
                }
            }
            """,
            """
            using FfxivImeBridge.Fcitx;
            namespace FfxivImeBridge.Capture
            {
                class C
                {
                    void M(KeySym keySym, KeyCode keyCode) { }
                }
            }
            """,
            Flag(5, 16, "keySym", "KeySym", "uint"),
            Flag(5, 29, "keyCode", "KeyCode", "uint")
        );
    }

    [Fact]
    public async Task Every_domain_is_fixed_in_one_pass_over_fields_properties_locals_and_return_types()
    {
        await Run(
            """
            namespace FfxivImeBridge.NativeWrite
            {
                class C
                {
                    int cursorIndex;
                    public int? CursorByteOffset { get; }
                    int ScanCode() => default;
                    void M()
                    {
                        int byteOffset = default;
                        int vk = 0;
                    }
                }
            }
            """,
            """
            using FfxivImeBridge.Fcitx;
            namespace FfxivImeBridge.NativeWrite
            {
                class C
                {
                    CodePointIndex cursorIndex;
                    public ByteOffset? CursorByteOffset { get; }
                    ScanCode ScanCode() => default;
                    void M()
                    {
                        ByteOffset byteOffset = default;
                        int vk = 0;
                    }
                }
            }
            """,
            Flag(5, 9, "cursorIndex", "CodePointIndex", "int"),
            Flag(6, 16, "CursorByteOffset", "ByteOffset", "int"),
            Flag(7, 9, "ScanCode", "ScanCode", "int"),
            Flag(10, 13, "byteOffset", "ByteOffset", "int")
        );
    }

    [Fact]
    public async Task A_name_that_only_contains_a_domain_word_or_sits_outside_the_domains_namespace_is_left_alone()
    {
        // Set1ScanCode keeps its E0 prefix and is stored as an int; the Fcitx library's Preedit.CursorIndex is a UTF-16 index.
        await Run(
            """
            namespace FfxivImeBridge.Fcitx
            {
                class C
                {
                    public int Set1ScanCode { get; }
                    public int CursorIndex { get; }
                    const int keyCodeOfK = 45;
                    public int KeyCodeOfK() => 0;
                }
            }
            """,
            """
            namespace FfxivImeBridge.Fcitx
            {
                class C
                {
                    public int Set1ScanCode { get; }
                    public int CursorIndex { get; }
                    const int keyCodeOfK = 45;
                    public int KeyCodeOfK() => 0;
                }
            }
            """
        );
    }

    [Fact]
    public async Task A_declaration_already_typed_as_the_domain_is_left_alone()
    {
        await Run(
            """
            namespace FfxivImeBridge.Capture
            {
                class C
                {
                    void M(Fcitx.KeySym keySym, VirtualKey virtualKey) { }
                }
            }
            """,
            """
            namespace FfxivImeBridge.Capture
            {
                class C
                {
                    void M(Fcitx.KeySym keySym, VirtualKey virtualKey) { }
                }
            }
            """
        );
    }

    [Fact]
    public async Task A_pragma_suppresses_a_declaration_that_is_not_the_domain()
    {
        await Run(
            """
            namespace FfxivImeBridge.Capture
            {
                #pragma warning disable FFIB0001
                record struct ToggleKey(int Modifiers, int ScanCode);
                #pragma warning restore FFIB0001
            }
            """,
            """
            namespace FfxivImeBridge.Capture
            {
                #pragma warning disable FFIB0001
                record struct ToggleKey(int Modifiers, int ScanCode);
                #pragma warning restore FFIB0001
            }
            """
        );
    }
}
