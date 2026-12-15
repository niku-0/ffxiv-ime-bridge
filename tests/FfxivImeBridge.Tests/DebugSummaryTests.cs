using FfxivImeBridge.Session;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class DebugSummaryTests
{
    [Fact]
    public async Task The_copied_composition_summary_leaves_out_preedit_and_candidates_outside_the_chat_box()
    {
        var fcitx = new FakeFcitx();
        var session = await ForwardingSession.OpenAsync(fcitx, _ => { }, _ => { });
        session.ObserveFocus(Fields.MarketSearch);
        fcitx.Created[^1].Compose("秘密");
        session.TakeSnapshot();

        Assert.DoesNotContain("秘密", DebugWindow.CompositionSummary(session, withText: false));
        Assert.Contains("秘密", DebugWindow.CompositionSummary(session, withText: true));
    }
}
