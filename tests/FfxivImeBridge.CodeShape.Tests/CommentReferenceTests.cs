using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace FfxivImeBridge.CodeShape.Tests;

/// <summary>
/// Comments in src/ name the decision or the archived ticket behind a line by a path, never by a ticket number or a milestone:
/// those numbers mean nothing once the archive leaves the working tree. Every cited ADR must exist in the tree, and every
/// cited archived ticket must exist at the tag that holds it. Reads the source only and runs none of it.
/// </summary>
public sealed class CommentReferenceTests
{
    private static readonly Regex BareReference = new(@"(?i:\bticket)\s+\d+\b|\bM\d+(\.\d+)?\b", RegexOptions.CultureInvariant);
    private static readonly Regex AdrPath = new(@"docs/adr/[\w.-]+\.md", RegexOptions.CultureInvariant);
    private static readonly Regex TaggedArchivePath = new(@"(?<tag>v\d+\.\d+\.\d+):(?<path>\.scratch/[\w./-]+\.md)", RegexOptions.CultureInvariant);

    [Fact]
    public void No_src_comment_names_a_ticket_or_a_milestone_by_number()
    {
        var findings = Comments().SelectMany(comment => BareReference.Matches(comment.Text).Select(match => $"{comment.Where}: '{match.Value}'")).ToList();
        if (findings.Count > 0)
            Assert.Fail($"{findings.Count} bare ticket or milestone reference(s) in src comments:\n" + string.Join('\n', findings));
    }

    [Fact]
    public void Every_cited_ADR_and_archived_ticket_path_resolves()
    {
        var root = ProductionCode.RepositoryRoot();
        var findings = new List<string>();
        foreach (var comment in Comments())
        {
            foreach (var match in AdrPath.Matches(comment.Text).Select(m => m.Value))
            {
                if (!File.Exists(Path.Combine(root, match)))
                    findings.Add($"{comment.Where}: '{match}' is not in the tree");
            }

            foreach (Match match in TaggedArchivePath.Matches(comment.Text))
            {
                if (!GitObjectExists(root, $"{match.Groups["tag"].Value}:{match.Groups["path"].Value}"))
                    findings.Add($"{comment.Where}: '{match.Value}' does not resolve at its tag");
            }
        }

        if (findings.Count > 0)
            Assert.Fail($"{findings.Count} cited path(s) that do not resolve:\n" + string.Join('\n', findings));
    }

    private static bool GitObjectExists(string root, string spec)
    {
        using var git = Process.Start(
            new ProcessStartInfo("git", ["cat-file", "-e", spec])
            {
                WorkingDirectory = root,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            }
        )!;
        git.WaitForExit();
        return git.ExitCode == 0;
    }

    /// <summary>Every comment in the production source, with its file and line, skipping generated code under obj and bin.</summary>
    private static IEnumerable<(string Where, string Text)> Comments()
    {
        var root = ProductionCode.RepositoryRoot();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path);
            if (relative.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
                continue;

            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);
            foreach (var trivia in tree.GetRoot().DescendantTrivia())
            {
                if (!IsComment(trivia))
                    continue;

                var line = tree.GetLineSpan(trivia.Span).StartLinePosition.Line + 1;
                yield return ($"{relative.Replace('\\', '/')}:{line}", trivia.ToFullString());
            }
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);
}
