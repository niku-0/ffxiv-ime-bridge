using System.Diagnostics.CodeAnalysis;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge.Capture;

/// <summary>
/// The Gate for the mouse (ADR-0003): decides, per button message and wheel
/// notch and before the game sees it, by hit-testing the plan the overlay drew
/// last frame. While the session's gate is active, the Chat Box
/// focused and a Composition shown: over the candidate box every press, its
/// release and the wheel are Swallowed — a left press on a row selects that
/// candidate, on <c>▲</c>/<c>▼</c> pages, the wheel pages, other buttons and
/// the padding do nothing; over the preedit Swallowed and inert; anywhere else
/// passed untouched. A release goes where its button's press went, wherever it
/// is released. The calls are fire-and-forget: fcitx5's
/// <c>UpdateClientSideUI</c> arrives out of band and the tick renders it. Not
/// thread-safe: it lives on the game's message pump.
/// </summary>
internal sealed class MouseGate(Func<CompositionPlan?> lastPlan)
{
    /// <summary>Where each button's press went; null while the button is up (or its press went by before the gate saw it).</summary>
    private readonly GateVerdict?[] presses = new GateVerdict?[Enum.GetValues<MouseButton>().Length];

    /// <param name="session">The session that is called; null while there is none.</param>
    /// <param name="frame">The Composition as the frame snapshot holds it, which is what the overlay drew the plan from; the live state may be ahead of the plan.</param>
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

    /// <summary>Whether the gate acts: the session is active, the Chat Box focused and a Composition shown, with the plan the overlay drew. When it does not, the message is the game's.</summary>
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

    /// <summary>The decision for a point off the candidate box (null over it): passed off the overlay, swallowed and inert on the preedit.</summary>
    private static GateDecision.Mouse? Outside(HitZone zone) =>
        zone switch
        {
            HitZone.Outside => new GateDecision.Mouse(GateVerdict.Pass, MouseRule.Outside),
            HitZone.Preedit => new GateDecision.Mouse(GateVerdict.Swallow, MouseRule.Preedit),
            HitZone.CandidateBox => null,
            _ => null,
        };
}
