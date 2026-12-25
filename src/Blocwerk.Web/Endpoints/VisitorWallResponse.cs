// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>What went on at a public wall and who climbs there, as one visit shows it. It carries no id of a person.</summary>
/// <param name="Activity">The newest activity on the wall's published boulders, newest first.</param>
/// <param name="Members">The names of the members who share their info, in name order. Nothing says how many do not.</param>
/// <param name="Leaderboard">The leaderboard, best first; missing where the owner has not switched it on for visitors.</param>
/// <param name="View3D">Whether <c>/walls/{w}/3d</c> has something to show: <c>Ok</c>, <c>NoGeometry</c> or <c>InvalidGeometry</c>.</param>
public sealed record VisitorWallResponse(
    IReadOnlyList<VisitorActivityRow> Activity, IReadOnlyList<string> Members, IReadOnlyList<VisitorScoreRow>? Leaderboard, string View3D)
{
    internal static VisitorWallResponse Of(PublicWallGlance wall) => new(
        VisitorActivityRow.Of(wall.People.Activity),
        wall.People.Members,
        wall.Leaderboard?.Select(r => new VisitorScoreRow(r.Name, r.Hidden, r.HardestSendGrade, r.Score)).ToList(),
        wall.View3D.ToString());
}
