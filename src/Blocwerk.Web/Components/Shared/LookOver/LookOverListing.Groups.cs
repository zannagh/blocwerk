// <copyright file="LookOverListing.Groups.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>
/// The holds the update could not find that are asked about as a group, each group with one confirm: those that look
/// unchanged on the new photo, and several old holds that lie on one new hold (a board or a volume where there were
/// small holds). Only holds no boulder uses, or used when the page opened: a boulder's hold is always asked alone.
/// Every hold of a group stays listed and can be opened and answered alone.
/// </summary>
public sealed partial class LookOverListing
{
    /// <summary>How many old holds have to lie on one new hold to be asked about together.</summary>
    public const int OnOneHoldAtLeast = 3;

    /// <summary>Gets how many scan questions are open: each leaves the old hold and the scan's guess on the wall as two holds.</summary>
    public int OpenScanQuestions => Findings.Count(f => f is { Kind: LookOverFindingKind.ScanUnsure, Status: LookOverFindingStatus.Open });

    /// <summary>Gets a value indicating whether it is still being worked out which open holds look unchanged.</summary>
    public bool CheckingLooks => Findings.Any(f => f is { LookPending: true, Status: LookOverFindingStatus.Open });

    /// <summary>The open holds that look unchanged, in the order they are asked; a group only from two on.</summary>
    /// <returns>The findings, or none.</returns>
    public IReadOnlyList<LookOverFindingView> LookUnchanged()
    {
        var group = Missing(null).Where(f => f is { Kind: LookOverFindingKind.NotFound, LooksUnchanged: true } && Unused(f)).ToList();
        return group.Count > 1 ? group : [];
    }

    /// <summary>Per new hold, the open old holds that lie on it, when there are at least <see cref="OnOneHoldAtLeast"/>.</summary>
    /// <returns>The groups, in the order their first hold is asked.</returns>
    public IReadOnlyList<IReadOnlyList<LookOverFindingView>> OnOneNewHold() =>
        Missing(null)
            .Where(f => f is { Kind: LookOverFindingKind.SameSpot, OtherHoldId: not null } && Unused(f))
            .GroupBy(f => f.OtherHoldId!.Value)
            .Where(g => g.Count() >= OnOneHoldAtLeast)
            .Select(g => (IReadOnlyList<LookOverFindingView>)g.ToList())
            .ToList();

    /// <summary>The grouped questions: none for one boulder's holds, else the unchanged-looking holds, then the holds on one new hold.</summary>
    /// <param name="boulderId">Only the holds of this boulder.</param>
    /// <returns>The groups.</returns>
    public IReadOnlyList<LookOverGroup> Groups(Guid? boulderId)
    {
        if (boulderId is not null)
        {
            return [];
        }

        var unchanged = LookUnchanged();
        var groups = unchanged.Count > 0 ? new List<LookOverGroup> { new(LookOverGroupKind.LookUnchanged, unchanged) } : [];
        groups.AddRange(OnOneNewHold().Select(g => new LookOverGroup(LookOverGroupKind.OnOneNewHold, g)));
        return groups;
    }

    /// <summary>The holds the update could not find that are asked about one by one: all of them for a boulder, else all but the groups'.</summary>
    /// <param name="boulderId">Only the holds of this boulder.</param>
    /// <returns>The findings, in the order they are asked.</returns>
    public IReadOnlyList<LookOverFindingView> MissingAlone(Guid? boulderId)
    {
        if (boulderId is not null)
        {
            return Missing(boulderId);
        }

        var grouped = Groups(null).SelectMany(g => g.Findings).Select(f => f.Id).ToHashSet();
        return Missing(null).Where(f => !grouped.Contains(f.Id)).ToList();
    }

    /// <summary>The holds a group asks about in its first hold's place, which the deck therefore does not ask about alone.</summary>
    private HashSet<Guid> InsideGroups(Guid? boulderId) =>
        Groups(boulderId).SelectMany(g => g.Findings.Skip(1)).Select(f => f.Id).ToHashSet();

    private bool Unused(LookOverFindingView finding) => finding.Boulders.Count == 0 && !OnBoulder(finding);
}
