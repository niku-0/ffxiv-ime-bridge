using System.Diagnostics;

namespace FfxivImeBridge.CodeShape.Tests;

internal sealed record Result(int ExitCode, string Output, string Error)
{
    public string Succeeded() => ExitCode == 0 ? Output.TrimEnd('\n') : throw new InvalidOperationException($"exit {ExitCode}: {Error}");
}

internal sealed class ScratchRepository : IDisposable
{
    private const string Utc = "UTC";

    private readonly string root = Directory.CreateTempSubdirectory("scratch-repository-").FullName;

    public ScratchRepository()
    {
        Run(root, Utc, "git", null, "init", "--quiet", "--bare", "--initial-branch=main", "remote.git").Succeeded();
        Run(root, Utc, "git", null, "init", "--quiet", "--initial-branch=main", "work").Succeeded();
        Git(Utc, "remote", "add", "origin", "../remote.git").Succeeded();
        Git(Utc, "config", "core.hooksPath", Path.Combine(ProductionCode.RepositoryRoot(), ".githooks")).Succeeded();
        Commit("readme.txt", "Add the readme", "2026-12-12T17:04:49+00:00");
        Git(Utc, "push", "--quiet", "--set-upstream", "origin", "main").Succeeded();
    }

    public string RemotePath => Path.Combine(root, "remote.git");

    private string Work => Path.Combine(root, "work");

    public Result Git(string zone, params string[] arguments) => Run(Work, zone, "git", null, arguments);

    public Result RunInWork(string program, params string[] arguments) => Run(Work, Utc, program, null, arguments);

    public string Head() => Git(Utc, "rev-parse", "HEAD").Succeeded();

    public Result Remote(params string[] arguments) => Run(RemotePath, Utc, "git", null, arguments);

    public string RemoteMain() => Remote("rev-parse", "main").Succeeded();

    public void Stage(string file)
    {
        File.WriteAllText(Path.Combine(Work, file), file);
        Git(Utc, "add", file).Succeeded();
    }

    public void Commit(string file, string subject, string date)
    {
        Stage(file);
        Run(Work, Utc, "git", date, "commit", "--quiet", "--no-verify", "--message", subject).Succeeded();
    }

    public void Merge(string branch, string subject, string date) =>
        Run(Work, Utc, "git", date, "merge", "--quiet", "--no-ff", "--no-verify", "--message", subject, branch).Succeeded();

    public void Dispose() => Directory.Delete(root, recursive: true);

    private Result Run(string directory, string zone, string program, string? date, params string[] arguments)
    {
        var info = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var name in info.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.Ordinal)).ToList())
            info.Environment.Remove(name);
        info.Environment["HOME"] = root;
        info.Environment["XDG_CONFIG_HOME"] = root;
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["TZ"] = zone;
        foreach (var role in new[] { "AUTHOR", "COMMITTER" })
        {
            info.Environment[$"GIT_{role}_NAME"] = "Scratch";
            info.Environment[$"GIT_{role}_EMAIL"] = "scratch@example.invalid";
            if (date is not null)
                info.Environment[$"GIT_{role}_DATE"] = date;
        }

        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Result(process.ExitCode, output, error.Result);
    }
}
