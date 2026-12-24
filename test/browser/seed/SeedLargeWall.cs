// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The Large wall (Wes's), for the new wall editor and its speed: 800 holds, 600 of them with an outline of 40 points,
/// every ninth marked as changed, every fifth without a colour, some with a suggested one, every third with a pull
/// direction. The last update left 20 moved holds, some new ones and 16 it did not find. Among the changed ones are a hold that sits on another, two that overlap, and one with a hole. A third of
/// the holds is used by one to eight boulders. The harness
/// switches the new editor on for this wall only.
/// </summary>
internal static class SeedLargeWall
{
    private const int Columns = 32;
    private const int Rows = 25;
    private const int OutlinePoints = 40;
    private const int Boulders = 30;

    // Row and column of the three special places, in the middle of the wall.
    private const int Base = (8 * Columns) + 10;
    private const int Overlapped = (9 * Columns) + 13;
    private const int WithHole = (10 * Columns) + 10;

    private static readonly string[] Colors = ["yellow", "red", "blue", "green", "orange", "purple", "black", "white"];

    public static void Add(BlocwerkDbContext db, Guid wallId, WallPanel panel, Guid setterId)
    {
        var random = new Random(7);
        var holds = Enumerable.Range(0, Columns * Rows).Select(i => Hold(wallId, panel, i, random)).ToList();

        var upper = holds[Base - 1];
        (upper.X, upper.Y, upper.StackedOnHoldId) = (holds[Base].X + 0.003, holds[Base].Y + 0.002, holds[Base].Id);
        var beside = holds[Overlapped - 1];
        (beside.X, beside.Y) = (holds[Overlapped].X + 0.011, holds[Overlapped].Y);
        holds[WithHole].ShapeHoles =
            [holds[WithHole].ShapePoints!.Select(p => new ShapePoint { Dx = p.Dx * 0.45, Dy = p.Dy * 0.45 }).ToList()];
        foreach (var hold in new[] { upper, holds[Base], beside, holds[Overlapped], holds[WithHole] })
        {
            hold.NeedsReview = true;
        }

        db.Holds.AddRange(holds);
        db.HoldGenerationLinks.AddRange(holds.Where((h, i) => !IsNew(h, i)).Select(h => Carried(wallId, h, holds.IndexOf(h))));
        AddBoulders(db, wallId, panel, holds, setterId);
    }

    /// <summary>Every third hold is used by 0 to 8 of them, one after the other, so the last steps of the usage colours have holds too.</summary>
    private static void AddBoulders(BlocwerkDbContext db, Guid wallId, WallPanel panel, List<Hold> holds, Guid setterId)
    {
        var boulders = Enumerable.Range(1, Boulders)
            .Select(n => new Boulder { WallId = wallId, Name = $"Large {n}", Grade = "6A", CreatedByUserId = setterId, Generation = panel.Generation })
            .ToList();
        db.Boulders.AddRange(boulders);
        for (var i = 2; i < holds.Count; i += 3)
        {
            for (var n = 0; n < i / 3 % 9; n++)
            {
                db.BoulderHolds.Add(new BoulderHold { BoulderId = boulders[(i + n) % Boulders].Id, HoldId = holds[i].Id });
            }
        }
    }

    private static bool IsMoved(int i) => i % 40 == 4;

    private static bool IsNew(Hold hold, int i) => i % 16 == 7 && !hold.NeedsReview && hold.KeptUnconfirmedGeneration is null;

    /// <summary>The hold's line back to the generation before; its predecessor is gone, which the line outlives.</summary>
    private static HoldGenerationLink Carried(Guid wallId, Hold hold, int i) => new()
    {
        WallId = wallId, NewHoldId = hold.Id, FromGeneration = hold.Generation - 1, ToGeneration = hold.Generation,
        MoveDistanceMm = IsMoved(i) ? 60 : null,
        MoveOutcome = IsMoved(i) ? HoldMoveOutcome.Kept : null,
    };

    private static Hold Hold(Guid wallId, WallPanel panel, int i, Random random)
    {
        var radius = 0.007 + (random.NextDouble() * 0.009);
        return new Hold
        {
            // Rising with the hold's number and not random: every run has the holds in the same order.
            Id = new Guid(i + 1, 0, 0, new byte[8]),
            WallId = wallId, WallPanelId = panel.Id, Generation = panel.Generation,
            X = 0.025 + (i % Columns * 0.0305) + (random.NextDouble() * 0.006),
            Y = 0.025 + (i / Columns * 0.039) + (random.NextDouble() * 0.006),
            Radius = radius,
            Color = i % 5 == 0 ? null : Colors[i % Colors.Length],
            Category = i % 7 == 6 ? HoldCategory.Foot : HoldCategory.Hand,
            ProposedColor = i % 8 == 5 ? Colors[5] : null,
            NeedsReview = i % 9 == 0 || IsMoved(i),
            KeptUnconfirmedGeneration = i % 50 == 21 ? panel.Generation : null,
            PullDx = i % 3 == 0 ? 0 : null,
            PullDy = i % 3 == 0 ? 0.03 : null,
            ShapePoints = i % 4 == 3 ? null : Outline(radius, random),
        };
    }

    private static List<ShapePoint> Outline(double radius, Random random) =>
        Enumerable.Range(0, OutlinePoints)
            .Select(k =>
            {
                var angle = k * 2 * Math.PI / OutlinePoints;
                var reach = radius * (0.75 + (random.NextDouble() * 0.35));
                return new ShapePoint { Dx = Math.Cos(angle) * reach, Dy = Math.Sin(angle) * reach };
            })
            .ToList();
}
