using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.Text;

namespace FfxivImeBridge.CodeShape.Tests;

/// <summary>
/// The production projects loaded from source with MSBuildWorkspace, and every place in them that names a symbol.
/// Nothing is compiled to an output or run: the workspace only reads the source and its compilation.
/// </summary>
internal sealed class ProductionCode
{
    private static readonly string[] ProductionFolders = ["src/", "tools/FfxivImeBridge.TransportProbe/"];

    private readonly Dictionary<string, List<Site>> sitesByKey;

    private ProductionCode(List<(ISymbol Symbol, string Project)> declared, Dictionary<string, List<Site>> sites, List<string> compilationErrors)
    {
        Declared = declared;
        sitesByKey = sites;
        CompilationErrors = compilationErrors;
    }

    /// <summary>
    /// Every type and member the production projects declare, with the project that declares it. Compiler-generated members
    /// are included, so the rules can name what they skip.
    /// </summary>
    public IReadOnlyList<(ISymbol Symbol, string Project)> Declared { get; }

    /// <summary>The compilation errors in the production projects, which would hide references the rules need.</summary>
    public IReadOnlyList<string> CompilationErrors { get; }

    /// <summary>Every production name that binds to <paramref name="symbol"/>, with the project it sits in.</summary>
    public IReadOnlyList<Site> SitesOf(ISymbol symbol) => sitesByKey.TryGetValue(Key(symbol), out var sites) ? sites : [];

    public static async Task<ProductionCode> LoadAsync()
    {
        MSBuildLocator.RegisterDefaults();
        var root = RepositoryRoot();
        using var workspace = MSBuildWorkspace.Create();
        var projects = new List<Project>();
        foreach (var folder in ProductionFolders)
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories))
            {
                projects.Add(await workspace.OpenProjectAsync(path));
            }
        }

        var sites = new Dictionary<string, List<Site>>();
        var declared = new List<(ISymbol Symbol, string Project)>();
        var errors = new List<string>();
        foreach (var project in projects)
        {
            var compilation = await project.GetCompilationAsync() ?? throw new InvalidOperationException(project.Name);
            errors.AddRange(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => $"{project.Name}: {d}"));
            AddNamespace(compilation.Assembly.GlobalNamespace, project.Name, declared);
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var node in (await tree.GetRootAsync()).DescendantNodesAndSelf())
                {
                    if (!IsNameSite(node))
                    {
                        continue;
                    }

                    var symbol = model.GetSymbolInfo(node).Symbol;
                    if (symbol is null)
                    {
                        continue;
                    }

                    var key = Key(symbol);
                    if (!sites.TryGetValue(key, out var list))
                    {
                        sites[key] = list = [];
                    }

                    list.Add(new Site(project.Name, tree, node.Span));
                }
            }
        }

        return new ProductionCode(declared, sites, errors);
    }

    private static void AddNamespace(INamespaceSymbol namespaceSymbol, string project, List<(ISymbol, string)> declared)
    {
        foreach (var member in namespaceSymbol.GetMembers())
        {
            if (member is INamespaceSymbol child)
            {
                AddNamespace(child, project, declared);
            }
            else if (member is INamedTypeSymbol type)
            {
                AddType(type, project, declared);
            }
        }
    }

    private static void AddType(INamedTypeSymbol type, string project, List<(ISymbol, string)> declared)
    {
        declared.Add((type, project));
        foreach (var member in type.GetMembers())
        {
            if (member is INamedTypeSymbol nested)
            {
                AddType(nested, project, declared);
            }
            else if (IsAnalyzedMember(member))
            {
                declared.Add((member, project));
            }
        }
    }

    /// <summary>Ordinary methods, operators, constructors, properties, fields and events; accessors belong to their property.</summary>
    private static bool IsAnalyzedMember(ISymbol member) =>
        member switch
        {
            IMethodSymbol method => method.MethodKind
                is MethodKind.Ordinary
                    or MethodKind.Constructor
                    or MethodKind.UserDefinedOperator
                    or MethodKind.Conversion,
            IPropertySymbol or IFieldSymbol or IEventSymbol => true,
            _ => false,
        };

    /// <summary>
    /// The identity of a declaration that holds across compilations: each project is compiled on its own, so a library type
    /// seen from the plugin is a different symbol object from the library's own. Accessors count as their property, and an
    /// extension method call counts as its declaring method.
    /// </summary>
    internal static string Key(ISymbol symbol)
    {
        var declaration = symbol switch
        {
            IMethodSymbol { ReducedFrom: { } declared } => declared,
            IMethodSymbol { AssociatedSymbol: { } associated } => associated,
            _ => symbol,
        };
        return declaration.OriginalDefinition.GetDocumentationCommentId() ?? declaration.OriginalDefinition.ToDisplayString();
    }

    private static bool IsNameSite(SyntaxNode node) =>
        node
            is IdentifierNameSyntax
                or GenericNameSyntax
                or ObjectCreationExpressionSyntax
                or ImplicitObjectCreationExpressionSyntax
                or ConstructorInitializerSyntax
                or ElementAccessExpressionSyntax
                or BinaryExpressionSyntax
                or PrefixUnaryExpressionSyntax
                or PostfixUnaryExpressionSyntax;

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FfxivImeBridge.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("FfxivImeBridge.sln is not above the test output.");
    }
}

/// <summary>One production name: the project it sits in, and the syntax span that names the symbol.</summary>
internal sealed record Site(string ProjectName, SyntaxTree Tree, TextSpan Span);
