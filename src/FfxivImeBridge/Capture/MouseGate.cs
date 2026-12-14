using System.Diagnostics.CodeAnalysis;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge.Capture;

/// <summary>
/// The calls are fire-and-forget: fcitx5's UpdateClientSideUI arrives out of band and the tick renders it.
/// </summary>
internal sealed class MouseGate(Func<CompositionPlan?> lastPlan)
{
    private readonly GateVerdict?[] presses = new GateVerdict?[Enum.GetValues<MouseButton>().Length];

    public GateDecision.Mouse Decide(ForwardingSession? session, CompositionState frame, MouseMessage message) =>
        message.Match(
            notMouse: _ => new GateDecision.Mouse(GateVerdict.Pass, MouseRule.Inactive),
            press: press =>
            {
                var decision = DecidePress(session, frame, press);
                presses[(int)press.Button] = decision.Verdict;
                return decision;
            },
            release: release =>
            {
                var verdict = presses[(int)release.Button] ?? GateVerdict.Pass;
                presses[(int)release.Button] = null;
                return new GateDecision.Mouse(verdict, MouseRule.FollowsPress);
            },
            wheel: wheel => DecideWheel(session, frame, wheel)
        );

    private bool TryActOn(
        ForwardingSession? candidate,
        CompositionState frame,
        [NotNullWhen(true)] out ForwardingSession? session,
        [NotNullWhen(true)] out CompositionPlan? plan
    )
    {
        session = candidate is { GateActive: true, ChatBoxFocused: true } active && !frame.Preedit.IsEmpty ? active : null;
        plan = session is null ? null : lastPlan();
        return plan is not null;
    }

    private GateDecision.Mouse DecideWheel(ForwardingSession? candidate, CompositionState frame, MouseMessage.Wheel wheel)
    {
        if (!TryActOn(candidate, frame, out var session, out var plan))
            return new GateDecision.Mouse(GateVerdict.Pass, MouseRule.Inactive);
        var outside = Outside(plan.ZoneAt(wheel.Point));
        if (outside is not null)
            return outside;
        if (wheel.Delta > 0)
            session.PreviousPage();
        else
            session.NextPage();
        return new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Page);
    }

    private GateDecision.Mouse DecidePress(ForwardingSession? candidate, CompositionState frame, MouseMessage.Press press)
    {
        if (!TryActOn(candidate, frame, out var session, out var plan))
            return new GateDecision.Mouse(GateVerdict.Pass, MouseRule.Inactive);
        var outside = Outside(plan.ZoneAt(press.Point));
        if (outside is not null)
            return outside;

        if (press.Button != MouseButton.Left || plan.RegionAt(press.Point) is not { } region)
            return new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.CandidateBox);

        return region.Match(
            selectCandidate: select =>
            {
                session.SelectCandidate(select.Candidate);
                return new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Candidate);
            },
            previousPage: _ =>
            {
                session.PreviousPage();
                return new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Page);
            },
            nextPage: _ =>
            {
                session.NextPage();
                return new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Page);
            }
        );
    }

    private static GateDecision.Mouse? Outside(HitZone zone) =>
        zone switch
        {
            HitZone.Outside => new GateDecision.Mouse(GateVerdict.Pass, MouseRule.Outside),
            HitZone.Preedit => new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Preedit),
            HitZone.CandidateBox => null,
            _ => null,
        };
}
