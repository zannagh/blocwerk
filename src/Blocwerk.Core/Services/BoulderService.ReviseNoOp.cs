// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    /// <summary>
    /// True when applying this revise would leave the boulder exactly as it already is, so the
    /// call is a no-op replay of an earlier apply. Only fields the caller actually supplied are
    /// compared, mirroring the "null argument leaves the stored value untouched" contract.
    /// </summary>
    private static bool RevisionIsNoOp(
        Boulder boulder,
        List<BoulderHoldInput>? updatedHolds,
        string? name,
        string? grade,
        bool? kickboardFootholdsOn,
        bool? handsFollowFeet,
        string? footColorOnly,
        bool noMatch,
        IReadOnlyList<Guid>? setterUserIds,
        string? customRule,
        BoulderStyle? styles = null,
        BoulderHoldTypeChange? holdType = null,
        IReadOnlyList<string?>? lapGrades = null)
    {
        var effectiveHandsFollowFeet = handsFollowFeet ?? boulder.HandsFollowFeet;
        if (updatedHolds is not null)
        {
            var target = EnforceHandsFollowFeet(updatedHolds, effectiveHandsFollowFeet)
                .Select(h => (h.HoldId, h.Type, h.Usage))
                .ToHashSet();
            var current = boulder.BoulderHolds
                .Select(h => (h.HoldId, h.Type, h.Usage))
                .ToHashSet();

            if (!current.SetEquals(target))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(name) && boulder.Name != name.Trim())
        {
            return false;
        }

        if (grade != null && boulder.Grade != NormalizeGrade(grade))
        {
            return false;
        }

        if (lapGrades != null && !(boulder.LapGrades ?? []).SequenceEqual(LapGrades.Normalize(lapGrades) ?? []))
        {
            return false;
        }

        if (kickboardFootholdsOn.HasValue && boulder.KickboardFootholdsOn != kickboardFootholdsOn.Value)
        {
            return false;
        }

        if (handsFollowFeet.HasValue && boulder.HandsFollowFeet != handsFollowFeet.Value)
        {
            return false;
        }

        if (footColorOnly != null && boulder.FootColorOnly != NormalizeFootColor(footColorOnly))
        {
            return false;
        }

        // noMatch is a plain bool the revise path always writes (see ReviseBoulderAsync), so a
        // revision that only flips it must not be mistaken for a no-op replay.
        if (boulder.NoMatch != noMatch)
        {
            return false;
        }

        if (customRule != null && boulder.CustomRule != BoulderCustomRule.Normalize(customRule, boulder.CustomRule))
        {
            return false;
        }

        if (styles.HasValue && boulder.Styles != BoulderStyles.Normalize(styles.Value))
        {
            return false;
        }

        if (holdType is { } change && boulder.HoldTypes != change.ApplyTo(boulder.HoldTypes))
        {
            return false;
        }

        // Setters are replaced only when the caller supplied them (null = leave untouched). A
        // supplied set that differs from the stored setters is a real change, not a replay.
        if (setterUserIds != null)
        {
            var targetSetters = setterUserIds.Where(id => id != Guid.Empty).ToHashSet();
            var currentSetters = boulder.Setters.Select(s => s.UserId).ToHashSet();
            if (!currentSetters.SetEquals(targetSetters))
            {
                return false;
            }
        }

        return true;
    }
}
