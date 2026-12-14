using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace FfxivImeBridge.Analyzers;

/// <summary>
/// The parsed AreaDependencies.txt. A line is <c>From -> To: reason</c> for one allowed edge or <c>A &lt;-> B: reason</c> for a
/// two-way pair that is kept on purpose; a blank line or a line starting with <c>#</c> is skipped. The reason is required.
/// </summary>
internal sealed class AreaDependencies
{
    public const string FileName = "AreaDependencies.txt";
    public const string RootNamespace = "FfxivImeBridge";
    public const string RootArea = "Root";

    private readonly HashSet<(string From, string To)> allowed = new();

    public List<(Location Where, string Problem)> Problems { get; } = new();

    public bool Allows(string from, string to) => allowed.Contains((from, to));

    /// <summary>The area of a type in the plugin or the library: its namespace below <c>FfxivImeBridge</c>, or Root for that namespace itself; null for any other namespace.</summary>
    public static string? AreaOf(string @namespace)
    {
        if (@namespace == RootNamespace)
            return RootArea;
        return @namespace.StartsWith(RootNamespace + ".", StringComparison.Ordinal) ? @namespace.Substring(RootNamespace.Length + 1) : null;
    }

    public static AreaDependencies Parse(AdditionalText file, CancellationToken token)
    {
        var result = new AreaDependencies();
        var text = file.GetText(token);
        if (text is null)
            return result;

        foreach (var line in text.Lines)
        {
            var content = line.ToString().Trim();
            if (content.Length == 0 || content.StartsWith("#", StringComparison.Ordinal))
                continue;

            var where = Location.Create(file.Path, line.Span, text.Lines.GetLinePositionSpan(line.Span));
            var colon = content.IndexOf(':');
            if (colon < 0 || content.Substring(colon + 1).Trim().Length == 0)
            {
                result.Problems.Add((where, "an edge needs a one-line reason after a colon"));
                continue;
            }

            var edge = content.Substring(0, colon);
            var twoWay = edge.Contains("<->");
            var parts = edge.Split(new[] { twoWay ? "<->" : "->" }, StringSplitOptions.None);
            if (parts.Length != 2 || parts.Any(part => part.Trim().Length == 0 || part.Trim().Contains(' ')))
            {
                result.Problems.Add((where, "write 'From -> To: reason' or 'A <-> B: reason'"));
                continue;
            }

            var from = parts[0].Trim();
            var to = parts[1].Trim();
            result.allowed.Add((from, to));
            if (twoWay)
                result.allowed.Add((to, from));
        }

        return result;
    }
}
