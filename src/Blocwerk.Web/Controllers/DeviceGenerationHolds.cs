// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder's holds at a generation, spelled as the data documents spell a hold and a boulder's hold.</summary>
public static class DeviceGenerationHolds
{
    /// <summary>The answer for <paramref name="rows"/>, the holds of <paramref name="boulder"/> at <paramref name="generation"/>.</summary>
    /// <param name="boulder">The boulder, with its own holds loaded.</param>
    /// <param name="generation">The generation the rows are of.</param>
    /// <param name="rows">The boulder's holds at that generation.</param>
    /// <returns>The holds by id, their roles, and how many of the boulder's holds have no row.</returns>
    public static DeviceBoulderThen Of(Boulder boulder, int generation, IReadOnlyList<BoulderHoldAtGeneration> rows)
    {
        var ordered = rows.OrderBy(r => r.HoldId).ToList();
        return new DeviceBoulderThen(
            generation,
            [.. ordered.Select(r => Document(r.Hold))],
            [.. ordered.Select(r => new BouldersDocumentHold(r.HoldId, r.Type.ToString(), r.Usage.ToString()))],
            BoulderGenerationView.UntranslatedHoldCount(boulder.BoulderHolds.Select(bh => bh.HoldId), rows));
    }

    /// <summary>
    /// The hold as the <c>holds</c> document spells it. The shared product is left out: an old row may name one that was
    /// merged since, and the Then view draws no product.
    /// </summary>
    private static HoldsDocumentHold Document(Hold hold) =>
        HoldsDocumentGrip.With(new(
            hold.Id,
            hold.WallPanelId,
            hold.Generation,
            hold.X,
            hold.Y,
            hold.Radius,
            hold.Color,
            hold.Category.ToString(),
            hold.HandType?.ToString(),
            hold.IsOnKickboard,
            hold.IsVirtual,
            hold.KeptUnconfirmedGeneration is not null,
            hold.StackedOnHoldId,
            Ring(hold.ShapePoints),
            Ring(hold.ShapeControlPoints),
            hold.ShapeHoles?.Select(r => (IReadOnlyList<DocumentPoint>)Ring(r)!).ToList(),
            Pull: null),
            StoredDirections.Of(hold));

    private static List<DocumentPoint>? Ring(IEnumerable<ShapePoint>? points) =>
        points?.Select(p => new DocumentPoint(p.Dx, p.Dy)).ToList();
}
