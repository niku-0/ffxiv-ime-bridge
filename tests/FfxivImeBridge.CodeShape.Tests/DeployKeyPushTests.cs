using Xunit;

namespace FfxivImeBridge.CodeShape.Tests;

public sealed class DeployKeyPushTests : IDisposable
{
    private const string Promise = "docs/agents/deploy-key-push.md: the script pushes only to one branch other than main or to one tag";

    private readonly ScratchRepository scratch = new();

    public DeployKeyPushTests()
    {
        Git("config", $"url.file://{scratch.RemotePath}.insteadOf", "git@github.com:niku-0/ffxiv-ime-bridge.git");
        scratch.Commit("a.txt", "Compose Japanese in one-line fields", "2026-12-13T21:35:05+00:00");
        Git("branch", "side");
        Git("tag", "v0.1.3");
        Git("symbolic-ref", "refs/heads/trunk", "refs/heads/main");
    }

    public void Dispose() => scratch.Dispose();

    [Theory]
    [InlineData("main", "main")]
    [InlineData("main", "heads/main")]
    [InlineData("main", "refs/heads/main")]
    [InlineData("main", "HEAD")]
    [InlineData("main", "@")]
    [InlineData("main", "trunk")]
    [InlineData("side", "HEAD:main")]
    [InlineData("side", "HEAD:heads/main")]
    [InlineData("side", "HEAD:refs/heads/main")]
    [InlineData("side", "refs/heads/*")]
    [InlineData("side", "refs/heads/*:refs/heads/*")]
    [InlineData("side", "refs/heads/m*:refs/heads/m*")]
    [InlineData("side", ":")]
    public void A_refspec_that_reaches_main_is_refused_and_nothing_is_pushed(string checkedOut, string refspec)
    {
        Git("checkout", "--quiet", checkedOut);
        var before = RemoteRefs();

        var push = Push(refspec);

        Assert.True(push.ExitCode == 2 && push.Error.StartsWith("push-with-deploy-key: refusing", StringComparison.Ordinal), $"{Promise}\n{push}");
        Assert.Equal(before, RemoteRefs());
    }

    [Theory]
    [InlineData("side", "refs/heads/side")]
    [InlineData("heads/side", "refs/heads/side")]
    [InlineData("refs/heads/side", "refs/heads/side")]
    [InlineData("HEAD", "refs/heads/side")]
    [InlineData("HEAD:refs/heads/fix/side", "refs/heads/fix/side")]
    [InlineData("v0.1.3", "refs/tags/v0.1.3")]
    [InlineData("refs/tags/v0.1.3", "refs/tags/v0.1.3")]
    [InlineData("v0.1.3:refs/tags/v0.1.3", "refs/tags/v0.1.3")]
    public void Another_branch_or_a_tag_is_pushed_and_main_stays(string refspec, string updated)
    {
        Git("checkout", "--quiet", "side");
        var main = scratch.RemoteMain();

        Push(refspec).Succeeded();

        Assert.Equal(new HashSet<string> { $"{main} refs/heads/main", $"{scratch.Head()} {updated}" }, RemoteRefs());
    }

    [Fact]
    public void A_branch_that_tracks_main_is_pushed_under_its_own_name()
    {
        Git("checkout", "--quiet", "side");
        Git("config", "push.default", "upstream");
        Git("branch", "--quiet", "--set-upstream-to=origin/main", "side");
        var main = scratch.RemoteMain();

        Push("side").Succeeded();

        Assert.Equal(new HashSet<string> { $"{main} refs/heads/main", $"{scratch.Head()} refs/heads/side" }, RemoteRefs());
    }

    private void Git(params string[] arguments) => scratch.Git("UTC", arguments).Succeeded();

    private Result Push(string refspec) =>
        scratch.RunInWork(
            "env",
            "DEPLOY_KEY=not-a-key",
            "GIT_ALLOW_PROTOCOL=file",
            Path.Combine(ProductionCode.RepositoryRoot(), "tools", "push-with-deploy-key.sh"),
            "push",
            refspec
        );

    private HashSet<string> RemoteRefs() => [.. scratch.Remote("for-each-ref", "--format=%(objectname) %(refname)").Succeeded().Split('\n')];
}
