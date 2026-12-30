// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Controllers;

/// <summary>One of a gym's own grades, to add or change a boulder with: send its <paramref name="Id"/> as <c>levelId</c>.</summary>
/// <param name="Id">The level.</param>
/// <param name="Name">What the gym calls it.</param>
/// <param name="From">The easiest grade of its range, whole Font.</param>
/// <param name="To">The hardest; null for a top level that is open.</param>
/// <param name="CountsAs">The grade a boulder of this level has while nobody said how hard it is.</param>
public sealed record DeviceGradeLevel(Guid Id, string Name, string From, string? To, string CountsAs)
{
    /// <summary>The app's shape of <paramref name="levels"/>, in their order; null while the gym's own grades are off.</summary>
    public static IReadOnlyList<DeviceGradeLevel>? Of(IReadOnlyList<GymGradeLevel>? levels) =>
        levels?.Select(l => new DeviceGradeLevel(l.Id, l.Name, l.From, l.To, l.CountsAs)).ToList();
}
