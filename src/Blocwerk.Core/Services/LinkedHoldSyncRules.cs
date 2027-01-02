// <copyright file="LinkedHoldSyncRules.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// The pure reconciliation rule for ONE group of linked holds (the same physical hold on several panels).
/// The physical, shared properties are name, colour, material, usage (<see cref="Hold.Category"/>), grip type and the
/// kickboard flag and the product, and the pull direction and squeeze axis, which only fill gaps. Position, shape, radius and the per-panel measurements are per photograph and never touched.
/// <para>
/// Per property, the value of the FIRST hold in <c>ordered</c> that has a non-default one is the group's value, and every
/// member takes it. "Default" is blank / null / Hand / not on the kickboard, so a default is filled from whichever side has a
/// value. When members hold DIFFERENT non-default values (only colour, material, grip type and name can), the order decides:
/// the winner panel's hold first, then the most central panel. The conflict is recorded in the report, never silent.
/// </para>
/// </summary>
public static class LinkedHoldSyncRules
{
    /// <summary>Applies the rule to one group, most-authoritative hold first.</summary>
    /// <param name="ordered">The group's holds, winner panel first and then most central first.</param>
    /// <param name="report">Receives the counts and conflicts.</param>
    /// <param name="photoSizes">Pixel sizes of the panel photos by panel id, for the pull direction; null copies it as it is.</param>
    /// <param name="readOnly">Holds that give their values to the others and are not written themselves; null when all may be.</param>
    public static void Apply(
        IReadOnlyList<Hold> ordered,
        HoldSyncReport report,
        IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes = null,
        IReadOnlySet<Guid>? readOnly = null)
    {
        if (ordered.Count < 2)
        {
            return;
        }

        bool Writes(Hold hold) => readOnly?.Contains(hold.Id) != true;

        report.Groups++;
        Sync(ordered, report, Writes, "Name", h => h.Name, (h, v) => h.Name = v, v => !string.IsNullOrWhiteSpace(v));
        SyncColor(ordered, report, Writes);
        Sync(ordered, report, Writes, "Material", h => h.Material, (h, v) => h.Material = v, v => v is not null);
        Sync(ordered, report, Writes, "GripType", h => h.HandType, (h, v) => h.HandType = v, v => v is not null);
        Sync(ordered, report, Writes, "Usage", h => h.Category, (h, v) => h.Category = v, v => v != HoldCategory.Hand);
        Sync(ordered, report, Writes, "Kickboard", h => h.IsOnKickboard, (h, v) => h.IsOnKickboard = v, v => v);
        Sync(ordered, report, Writes, "Product", h => h.HoldProductId, ReplaceProduct, v => v is not null);
        SyncPlaceInProduct(ordered, report, Writes);
        SyncPull(ordered, report, Writes, photoSizes);
        SyncSqueeze(ordered, report, Writes, photoSizes);
        Sync(ordered, report, Writes, "ForHand", h => h.ForHand, (h, v) => h.ForHand = v, v => v != HoldForHand.NotSaid);
        Sync(ordered, report, Writes, "WallArrow", h => h.UseWallArrow, (h, v) => h.UseWallArrow = v, v => v);
        SyncTurn(ordered, report, Writes);
    }

    // Fills the gaps only, as the pull does, and among holds of one product and set hold: a turn is of that shape.
    private static void SyncTurn(IReadOnlyList<Hold> ordered, HoldSyncReport report, Func<Hold, bool> writes)
    {
        foreach (var same in ordered.Where(h => h.HoldProductId is not null).GroupBy(h => (h.HoldProductId, h.SetMemberId)))
        {
            if (same.FirstOrDefault(h => h.TurnDeg is not null) is not { } winner)
            {
                continue;
            }

            foreach (var hold in same.Where(h => h.TurnDeg is null && writes(h)))
            {
                (hold.TurnDeg, hold.TurnFrameId) = (winner.TurnDeg, winner.TurnFrameId);
                report.Updated("Turn", hold.Id);
            }
        }
    }

    // What a hold said about its old product does not hold for the new one.
    private static void ReplaceProduct(Hold hold, Guid? product)
    {
        if (hold.HoldProductId != product)
        {
            (hold.SetMemberId, hold.Mount) = (null, null);
            hold.SetTurn(null);
        }

        hold.HoldProductId = product;
    }

    // Called only where the set hold differs: the turn was of the one before.
    private static void ReplaceMember(Hold hold, Guid? member)
    {
        hold.SetMemberId = member;
        hold.SetTurn(null);
    }

    // Member and mount only count with the product they belong to, so only twins of the same product exchange them.
    private static void SyncPlaceInProduct(IReadOnlyList<Hold> ordered, HoldSyncReport report, Func<Hold, bool> writes)
    {
        foreach (var same in ordered.Where(h => h.HoldProductId is not null).GroupBy(h => h.HoldProductId))
        {
            var twins = same.ToList();
            Sync(twins, report, writes, "SetMember", h => h.SetMemberId, ReplaceMember, v => v is not null);
            Sync(twins, report, writes, "Mount", h => h.Mount, (h, v) => h.Mount = v, v => v is not null);
        }
    }

    /// <summary>The squeeze axis fills the gaps only, as the pull direction does (<see cref="SyncPull"/>).</summary>
    private static void SyncSqueeze(
        IReadOnlyList<Hold> ordered,
        HoldSyncReport report,
        Func<Hold, bool> writes,
        IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        if (ordered.FirstOrDefault(h => h.SqueezeDx is not null) is not { } winner)
        {
            return;
        }

        foreach (var hold in ordered.Where(h => h.SqueezeDx is null && writes(h)))
        {
            HoldPullConversion.CopySqueeze(winner, hold, photoSizes);
            report.Updated("Squeeze", hold.Id);
        }
    }

    /// <summary>
    /// The pull direction fills the gaps only: a member without one takes the first member's that has one, converted to
    /// its own photo (<see cref="HoldPullConversion"/>). Members that have one keep it: the same arrow differs a little
    /// from photo to photo, so a difference is not a conflict, and a direction a person set on a panel is never replaced.
    /// </summary>
    private static void SyncPull(
        IReadOnlyList<Hold> ordered,
        HoldSyncReport report,
        Func<Hold, bool> writes,
        IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        if (ordered.FirstOrDefault(h => h.PullDx is not null) is not { } winner)
        {
            return;
        }

        foreach (var hold in ordered.Where(h => h.PullDx is null && writes(h)))
        {
            HoldPullConversion.CopyPull(winner, hold, photoSizes);
            report.Updated("Pull", hold.Id);
        }
    }

    /// <summary>
    /// Colour, with one addition to the rule: a colour a person set outranks one the detection only proposed
    /// (<see cref="Hold.HasProposedColor"/>), whatever the panel order, and a hold that takes its colour from a proposal
    /// is a proposal too. So a proposal never replaces a set colour, and one physical hold has one proposal.
    /// </summary>
    private static void SyncColor(IReadOnlyList<Hold> ordered, HoldSyncReport report, Func<Hold, bool> writes)
    {
        var setFirst = ordered.OrderBy(h => h.HasProposedColor ? 1 : 0).ToList();
        var before = ordered.ToDictionary(h => h.Id, h => h.Color);
        var shown = ordered.ToDictionary(h => h.Id, h => h.HasProposedColor);
        var winner = setFirst.FirstOrDefault(h => !string.IsNullOrWhiteSpace(h.Color));
        var proposed = winner is { HasProposedColor: true } ? winner.Color : null;
        Sync(setFirst, report, writes, "Color", h => h.Color, (h, v) => h.Color = v, v => !string.IsNullOrWhiteSpace(v));

        // Every member now has the winner's colour (or none), and the mark follows the winner. A mark left over from an
        // earlier proposal is dropped, so a hold later set to that same colour does not read as suggested again.
        foreach (var hold in ordered.Where(writes))
        {
            var shownBefore = shown[hold.Id];
            hold.ProposedColor = string.IsNullOrWhiteSpace(hold.Color) ? null : proposed;
            if (shownBefore != hold.HasProposedColor && before[hold.Id] == hold.Color)
            {
                report.Updated("Color", hold.Id);
            }
        }
    }

    private static void Sync<T>(
        IReadOnlyList<Hold> ordered,
        HoldSyncReport report,
        Func<Hold, bool> writes,
        string property,
        Func<Hold, T> get,
        Action<Hold, T> set,
        Func<T, bool> isSet)
    {
        var winner = ordered.FirstOrDefault(h => isSet(get(h)));
        if (winner is null)
        {
            return;
        }

        var value = get(winner);
        var replaced = ordered.Where(writes).Select(get).Where(isSet).Where(v => !Equals(v, value)).Distinct().ToList();
        if (replaced.Count > 0)
        {
            report.Conflicted(new HoldSyncConflict(property, winner.Id, $"{value}", [.. replaced.Select(v => $"{v}")]));
        }

        foreach (var hold in ordered.Where(h => writes(h) && !Equals(get(h), value)))
        {
            set(hold, value);
            report.Updated(property, hold.Id);
        }
    }
}
