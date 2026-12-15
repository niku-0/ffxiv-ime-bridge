using System.Reflection;
using Xunit;

namespace FfxivImeBridge.CodeShape.Tests;

public sealed class PluginOutputTests
{
    private static readonly string[] RuntimeAssemblies = ["FfxivImeBridge.Fcitx.dll", "FfxivImeBridge.dll", "Tmds.DBus.Protocol.dll"];

    [Fact]
    public void The_plugin_folder_the_release_zips_holds_only_runtime_assemblies()
    {
        var folder = typeof(PluginOutputTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "PluginOutputFolder").Value!;
        var shipped = Directory
            .EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            shipped.SequenceEqual(RuntimeAssemblies),
            $"DalamudPackager zips every DLL in {folder}, and players install them. The v0.1.3 zip carried the build-only CSharpier.MsBuild.dll this way.\n"
                + $"Expected: {string.Join(", ", RuntimeAssemblies)}\nFound: {string.Join(", ", shipped)}"
        );
    }
}
