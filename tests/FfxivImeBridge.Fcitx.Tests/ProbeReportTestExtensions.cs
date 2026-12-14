using FfxivImeBridge.Fcitx.Diagnostics;

namespace FfxivImeBridge.Fcitx.Tests;

internal static class ProbeReportTestExtensions
{
    extension(ProbeReport report)
    {
        public string? PreeditText => report.Steps.SingleOrDefault(s => s is { Name: TransportProbe.PreeditRung, Outcome: ProbeOutcome.Passed })?.Detail;
    }
}
