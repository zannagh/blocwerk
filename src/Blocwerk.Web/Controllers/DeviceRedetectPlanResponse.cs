// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.Controllers;

/// <summary>A re-detect plan: what applying it would do, its cards and the detections they come from.</summary>
/// <param name="PlanId">The kept plan to apply or discard; null when it has no proposals (nothing to do).</param>
/// <param name="ExpiresAt">When the kept plan is forgotten; null without one.</param>
/// <param name="Summary">What applying every default proposal would do.</param>
/// <param name="Proposals">The cards.</param>
/// <param name="Detections">The fresh detections the cards name by index.</param>
/// <param name="PhotoAspect">The panel photo's width over its height, for drawing the outlines.</param>
/// <param name="TurnedDown">Detections turned down as no hold.</param>
/// <param name="Untraced">Detections without a traced outline.</param>
public sealed record DeviceRedetectPlanResponse(
    Guid? PlanId,
    DateTimeOffset? ExpiresAt,
    PanelRedetectSummary Summary,
    IReadOnlyList<DeviceRedetectProposal> Proposals,
    IReadOnlyList<DeviceRedetectDetection> Detections,
    double PhotoAspect,
    int TurnedDown,
    int Untraced)
{
    /// <summary>The answer for <paramref name="plan"/>, kept under <paramref name="planId"/> when it is.</summary>
    public static DeviceRedetectPlanResponse From(PanelRedetectPlan plan, Guid? planId, DateTimeOffset? expiresAt) =>
        new(
            planId,
            expiresAt,
            plan.Summary,
            plan.Proposals.Select(DeviceRedetectProposal.From).ToList(),
            plan.Detections.Select((d, i) => DeviceRedetectDetection.From(d, i)).ToList(),
            plan.PhotoAspect,
            plan.TurnedDown,
            plan.Untraced);
}
