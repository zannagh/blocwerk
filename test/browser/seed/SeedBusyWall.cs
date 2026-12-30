// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The Busy wall (Pam's), which only the wall editor's pull-direction spec and the laps specs open: a panel crowded with
/// holds, as a real home wall is. Fixed layout, no randomness: a grid with a small offset per row, every fourth hold without a colour,
/// every third with a pull direction, every seventh a foot, every fifth with a traced octagon outline. The spec finds
/// holds by their order on the overlay, so nothing here may move without the spec moving with it.
/// </summary>
internal static class SeedBusyWall
{
    private static readonly string[] Colors = ["yellow", "red", "blue", "green", "orange", "purple", "black", "white"];

    public static void Add(BlocwerkDbContext db, Wall wall, WallPanel panel)
    {
        // The wall is at its panel's version: holds ahead of the wall are not current, and no boulder can be saved with them.
        wall.CurrentGeneration = panel.Generation;
        var i = 0;
        for (var row = 0; row < 7; row++)
        {
            for (var col = 0; col < 10; col++, i++)
            {
                var radius = 0.018 + (0.004 * ((i * 7) % 4));
                var hold = new Hold
                {
                    WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation,
                    X = 0.07 + (col * 0.095) + (row % 2 * 0.03), Y = 0.08 + (row * 0.13) + (col % 3 * 0.012),
                    Radius = radius,
                    Color = i % 4 == 3 ? null : Colors[i % Colors.Length],
                    Category = i % 7 == 6 ? HoldCategory.Foot : HoldCategory.Hand,
                    ShapePoints = i % 5 == 4 ? ShapePoint.DefaultOctagon(radius) : null,
                };
                if (i % 3 == 0)
                {
                    var angle = i * 0.9;
                    hold.SetPull(new ShapePoint { Dx = Math.Cos(angle) * radius * 2, Dy = Math.Sin(angle) * radius * 2 });
                }

                // One of each kind, for wall-pull-suggestions.spec: a sure one, a guess, and one without a direction.
                if (i is 31 or 40 or 37)
                {
                    hold.ProposePull(new ShapePoint { Dx = 0, Dy = 0.05 }, i switch { 31 => 9, 40 => 4, _ => 1 });
                }

                db.Holds.Add(hold);
            }
        }
    }

    /// <summary>The wall's one seeded boulder, a circuit for laps.spec: one lap 5, two 6A, three 6B.</summary>
    public static Guid AddCircuit(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var circuit = new Boulder
        {
            WallId = wall.Id, Name = "Round the wall", Grade = "5", LapGrades = ["6A", "6B"], CreatedByUserId = ownerId,
            PublishedAt = DateTimeOffset.UtcNow, Generation = wall.CurrentGeneration,
        };
        db.Boulders.Add(circuit);
        return circuit.Id;
    }
}
