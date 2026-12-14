using System.Diagnostics;
using Xunit;

namespace FfxivImeBridge.CodeShape.Tests;

/// <summary>
/// Commits and tags here are dated in UTC, so a pushed one does not show its author's time zone (docs/dev-plugin.md, "Commit dates").
/// Runs the repository's .githooks and tools/redate-utc.sh in real git, in a scratch repository with a bare remote. The subjects, moments
/// and merge are those of the first history the script re-dated. The local zone is EST5, a POSIX zone fixed at -0500 with no daylight
/// saving time, so every offset below holds in any season.
/// </summary>
public sealed class UtcCommitDateTests : IDisposable
{
    private const string Local = "EST5";
    private const string Utc = "UTC";

    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void A_commit_in_a_local_time_zone_is_refused_and_one_in_UTC_is_made()
    {
        var before = scratch.Head();
        scratch.Stage("a.txt");

        var refused = scratch.Git(Local, "commit", "--quiet", "--message", "Remove dead code");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("TZ=UTC git commit", refused.Error);
        Assert.Equal(before, scratch.Head());

        scratch.Git(Utc, "commit", "--quiet", "--message", "Remove dead code").Succeeded();
        Assert.Matches(@"^\S+ \S+ \+0000 \| \S+ \S+ \+0000$", scratch.Git(Utc, "log", "-1", "--format=%ai | %ci").Succeeded());
    }

    [Fact]
    public void An_amend_in_UTC_that_keeps_a_local_author_date_is_refused()
    {
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T16:35:05-05:00");
        var before = scratch.Head();

        var refused = scratch.Git(Utc, "commit", "--quiet", "--amend", "--no-edit");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("--date=now", refused.Error);
        Assert.Equal(before, scratch.Head());
    }

    [Fact]
    public void A_rebase_in_a_local_time_zone_is_refused()
    {
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T21:35:05+00:00");
        scratch.Git(Utc, "checkout", "--quiet", "-b", "side", "origin/main").Succeeded();
        scratch.Commit("b.txt", "Fail the build on missing enum arms", "2026-12-13T21:38:23+00:00");
        var before = scratch.Head();

        var refused = scratch.Git(Local, "rebase", "--quiet", "main");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("TZ=UTC git rebase", refused.Error);
        Assert.Equal(before, scratch.Head());
    }

    [Fact]
    public void A_push_that_would_publish_a_local_time_zone_is_refused_and_one_in_UTC_goes_through()
    {
        var published = scratch.RemoteMain();
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T16:35:05-05:00");

        var refused = scratch.Git(Utc, "push", "--quiet", "origin", "main");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("author 2026-12-13 16:35:05 -0500  committer 2026-12-13 16:35:05 -0500  Remove dead code", refused.Error);
        Assert.Equal(published, scratch.RemoteMain());

        scratch.Git(Utc, "reset", "--quiet", "--hard", "origin/main").Succeeded();
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T21:35:05+00:00");
        scratch.Git(Utc, "push", "--quiet", "origin", "main").Succeeded();
        Assert.Equal(scratch.Head(), scratch.RemoteMain());
    }

    /// <summary>
    /// A branch deleted on the server leaves its tracking ref behind until a fetch prunes it. Its commits are not on the remote, so
    /// pushing them again is checked like any other.
    /// </summary>
    [Fact]
    public void A_push_is_checked_against_the_remote_tip_and_not_a_stale_tracking_ref()
    {
        var published = scratch.RemoteMain();
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T16:35:05-05:00");
        scratch.Git(Utc, "push", "--quiet", "--no-verify", "origin", "main:side").Succeeded();
        scratch.Remote("branch", "--delete", "--force", "side").Succeeded();

        var refused = scratch.Git(Utc, "push", "--quiet", "origin", "main");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("Remove dead code", refused.Error);
        Assert.Equal(published, scratch.RemoteMain());
    }

    [Fact]
    public void A_push_of_a_tag_made_in_a_local_time_zone_is_refused()
    {
        scratch.Git(Local, "tag", "--annotate", "--message", "v0.1.3", "v0.1.3").Succeeded();

        var refused = scratch.Git(Utc, "push", "--quiet", "origin", "v0.1.3");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("v0.1.3  tagger -0500", refused.Error);
        Assert.Equal("", scratch.Git(Utc, "ls-remote", "--tags", "origin").Succeeded());
    }

    [Fact]
    public void Re_dating_writes_each_unpushed_date_as_UTC_at_the_same_moment_and_changes_nothing_else()
    {
        scratch.Commit("a.txt", "Remove dead code", "2026-12-13T16:35:05-05:00");
        scratch.Git(Utc, "checkout", "--quiet", "-b", "side", "origin/main").Succeeded();
        scratch.Commit("b.txt", "Fail the build on missing enum arms", "2026-12-13T21:38:23+00:00");
        var alreadyUtc = scratch.Head();
        scratch.Git(Utc, "checkout", "--quiet", "main").Succeeded();
        scratch.Merge("side", "Integrate task work", "2026-12-13T16:45:14-05:00");
        scratch.Commit("c.txt", "Remove the old plugin's agent docs", "2026-12-14T13:04:31-05:00");
        var trees = scratch.Git(Utc, "log", "--date-order", "--format=%T").Succeeded();

        scratch.Run(Path.Combine(ProductionCode.RepositoryRoot(), "tools", "redate-utc.sh")).Succeeded();

        Assert.Equal(
            """
            2026-12-14 18:04:31 +0000 | 2026-12-14 18:04:31 +0000 | Remove the old plugin's agent docs
            2026-12-13 21:45:14 +0000 | 2026-12-13 21:45:14 +0000 | Integrate task work
            2026-12-13 21:38:23 +0000 | 2026-12-13 21:38:23 +0000 | Fail the build on missing enum arms
            2026-12-13 21:35:05 +0000 | 2026-12-13 21:35:05 +0000 | Remove dead code
            2026-12-12 17:04:49 +0000 | 2026-12-12 17:04:49 +0000 | Add the readme
            """,
            scratch.Git(Utc, "log", "--date-order", "--format=%ai | %ci | %s").Succeeded()
        );
        Assert.Equal(trees, scratch.Git(Utc, "log", "--date-order", "--format=%T").Succeeded());
        Assert.Equal(alreadyUtc, scratch.Git(Utc, "rev-parse", "main~1^2").Succeeded());
        Assert.Equal(scratch.RemoteMain(), scratch.Git(Utc, "rev-parse", "main~3").Succeeded());
    }

    private sealed record Result(int ExitCode, string Output, string Error)
    {
        public string Succeeded() => ExitCode == 0 ? Output.TrimEnd('\n') : throw new InvalidOperationException($"exit {ExitCode}: {Error}");
    }

    /// <summary>
    /// A clone of a bare remote, with this repository's hooks turned on and one commit already pushed. Git runs with a scratch home and
    /// no system config, so the person's own settings and the shell's GIT_ variables do not reach it.
    /// </summary>
    private sealed class Scratch : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("utc-commit-dates-").FullName;

        public Scratch()
        {
            Run(root, Utc, "git", null, "init", "--quiet", "--bare", "--initial-branch=main", "remote.git").Succeeded();
            Run(root, Utc, "git", null, "init", "--quiet", "--initial-branch=main", "work").Succeeded();
            Git(Utc, "remote", "add", "origin", "../remote.git").Succeeded();
            Git(Utc, "config", "core.hooksPath", Path.Combine(ProductionCode.RepositoryRoot(), ".githooks")).Succeeded();
            Commit("readme.txt", "Add the readme", "2026-12-12T17:04:49+00:00");
            Git(Utc, "push", "--quiet", "--set-upstream", "origin", "main").Succeeded();
        }

        private string Work => Path.Combine(root, "work");

        public Result Git(string zone, params string[] arguments) => Run(Work, zone, "git", null, arguments);

        public Result Run(string program) => Run(Work, Utc, program, null);

        public string Head() => Git(Utc, "rev-parse", "HEAD").Succeeded();

        public Result Remote(params string[] arguments) => Run(Path.Combine(root, "remote.git"), Utc, "git", null, arguments);

        public string RemoteMain() => Remote("rev-parse", "main").Succeeded();

        public void Stage(string file)
        {
            File.WriteAllText(Path.Combine(Work, file), file);
            Git(Utc, "add", file).Succeeded();
        }

        /// <summary>A commit at <paramref name="date"/>, made as it was before the hooks existed, so the hooks do not run.</summary>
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
}
