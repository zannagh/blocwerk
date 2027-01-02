// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Public;

/// <summary>One detached page. Children share the same projection, never a member cache or a database context.</summary>
public sealed record PublicGuestPage(
    Wall Wall,
    string? PhotoSha,
    List<WallPanelInfo> Panels,
    List<HoldLinkPair> Links,
    BoulderStyleCatalog Styles,
    BoulderHoldTypeCatalog HoldTypes,
    IReadOnlyList<HoldsDocumentProduct> Products,
    IReadOnlyDictionary<Guid, string> Credits,
    Wall3DViewResult Model)
{
    /// <summary>Gets the shapes of the photos (<see cref="IPhotoShapeReader"/>): the panels', or the wall row's own without panels.</summary>
    public IReadOnlyDictionary<Guid, double> PhotoAspects { get; init; } = new Dictionary<Guid, double>();

    /// <summary>Gets the members a guest is shown as themselves; everybody else is a placeholder the page makes up.</summary>
    public PublicGuestPeople People { get; init; } = PublicGuestPeople.None;

    /// <summary>Gets the leaderboard as this visit shows it, or null where the owner has not switched it on for visitors.</summary>
    public IReadOnlyList<PublicLeaderboardEntry>? Leaderboard { get; init; }

    /// <summary>Gets the stamp this page was read under: what a watching page compares the wall's stamp with.</summary>
    public string? Stamp { get; init; }

    public IReadOnlyList<WallMeasuredAngle> Angles => Wall.Segments
        .Where(s => s.Kind == WallSegmentKind.Wall && WallMeasuredAngle.Stored(s.MeasuredAngle) is not null)
        .Select(s => new WallMeasuredAngle(s.Name, s.Angle, s.MeasuredAngle!.Value)).ToList();

    public IReadOnlyList<PanelHold> OnPanel(Guid id) => Wall.Holds.Where(h => h.WallPanelId == id)
        .Select(h => (Hold: h, Counted: HoldDirections.Of(StoredDirections.Of(h))))
        .Select(x => new PanelHold(x.Hold.Id, x.Hold.X, x.Hold.Y, x.Hold.Radius, x.Hold.Color, x.Hold.Category, x.Hold.ShapePoints,
            x.Hold.IsVirtual, x.Hold.ShapeHoles, x.Hold.KeptUnconfirmedGeneration.HasValue, x.Hold.StackedOnHoldId,
            x.Counted.Pull?.Dx, x.Counted.Pull?.Dy, x.Counted.Squeeze?.Dx, x.Counted.Squeeze?.Dy)).ToList();

    public IReadOnlyList<BoulderVariantView> Variants(Guid id)
    {
        var parent = Wall.Boulders.First(b => b.Id == id).ParentBoulderId ?? id;
        return Wall.Boulders.Where(b => b.Id != id && (b.Id == parent || b.ParentBoulderId == parent))
            .OrderByDescending(b => b.Id == parent).ThenBy(b => b.Name)
            .Select(b => new BoulderVariantView(b.Id, b.Name, LapGrades.Label(b.Grade, b.LapGrades), b.IsHistoric, b.Id == parent)).ToList();
    }
}
