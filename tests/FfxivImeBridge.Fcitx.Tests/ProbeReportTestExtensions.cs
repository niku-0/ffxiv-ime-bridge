using FfxivImeBridge.Fcitx.Diagnostics;

namespace FfxivImeBridge.Fcitx.Tests;

/// <summary>What the transport probe's report says about the preedit, as the tests read it.</summary>
internal static class ProbeReportTestExtensions
{
    extension(ProbeReport report)
    {
        /// <summary>The preedit fcitx5 sent back for the test key, when the ladder reached the top.</summary>
        public string? PreeditText => report.Steps.SingleOrDefault(s => s is { Name: TransportProbe.PreeditRung, Outcome: ProbeOutcome.Passed })?.Detail;
    }
}
