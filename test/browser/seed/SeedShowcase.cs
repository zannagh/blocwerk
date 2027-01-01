// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The made-up climber whose app views are the landing page's pictures (tests/landing-pictures.spec.mjs). Seeded only
/// with <c>BW_SHOWCASE=1</c>. The wall is the landing page's own photo with its outlines, and a few made-up friends
/// are members. The year of climbing is <see cref="SeedShowcaseYear"/>, the gym <see cref="SeedShowcaseGym"/>.
/// </summary>
internal static class SeedShowcase
{
    // The part of the photo's own coordinates (4032 x 2418) that its portrait crop shows.
    private const double CropLeft = 1693;
    private const double PhotoWidth = 1935;
    private const double PhotoHeight = 2418;

    // The boulder whose picture is taken: twelve outlined holds from the bottom of the wall to its top.
    private const string Pictured = "Sidewinder";

    private static readonly string[] Names =
    [
        "Morning Traverse", "Quiet Heels", "Paper Crimps", "Lantern", "Low Tide", Pictured, "Sunday Project",
        "Chalk Line", "Two Step", "Copper Fox", "Night Shift", "Kettle", "Slow Burn", "Pocket Change", "Tall Order",
        "Orange Crush", "Driftwood", "Matchbox", "Switchback", "Long Way Round", "Peanut", "Blue Hour", "Ledge End",
        "Warm Up Circuit", "Last Light", "Gecko", "Stepping Stones", "Fig Leaf",
    ];

    private static readonly string[] Grades = ["5", "5+", "6A", "6A+", "6B", "6B+", "6C", "6C+", "7A"];

    // Where many boulders go through: the heat map's red and yellow.
    private static readonly (double X, double Y)[] Hot = [(0.28, 0.30), (0.62, 0.45), (0.72, 0.22), (0.38, 0.66)];

    public static Guid Add(BlocwerkDbContext db, User climber, IReadOnlyList<User> friends, string repoRoot)
    {
        var landing = Path.Combine(repoRoot, "src", "Blocwerk.Web", "wwwroot", "img", "landing");
        var photo = File.ReadAllBytes(Path.Combine(landing, "phone", "wall-portrait.jpg"));
        var wall = new Wall { Name = "Garage wall", OwnerId = climber.Id };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = climber.Id, Role = WallRole.Admin });
        db.WallMembers.AddRange(friends.Select(f => new WallMember { WallId = wall.Id, UserId = f.Id, Role = WallRole.Member }));
        // The holds are at generation 0, so the panel is too (its default is 1).
        var panel = new WallPanel { WallId = wall.Id, Col = 0, Row = 0, Generation = 0, Photo = photo, PhotoContentType = "image/jpeg" };
        db.WallPanels.Add(panel);

        var holds = Holds(File.ReadAllText(Path.Combine(landing, "holds.svg")), wall.Id, panel.Id);
        var small = SmallHolds(wall.Id, panel.Id);
        db.Holds.AddRange(holds.Concat(small));
        var boulders = AddBoulders(db, wall.Id, climber.Id, holds, small);
        SeedShowcaseYear.Add(db, climber.Id, wall.Id, boulders.OrderBy(b => Array.IndexOf(Grades, b.Grade)).ToList());
        return wall.Id;
    }

    // The outlines of the landing page's photo that lie on its portrait crop, as holds.
    private static List<Hold> Holds(string svg, Guid wallId, Guid panelId) =>
        [.. Regex.Matches(svg, "<polygon points=\"([^\"]+)\"").SelectMany(match =>
        {
            var points = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split(',').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray())
                .ToList();
            var (cx, cy) = (points.Average(p => p[0]), points.Average(p => p[1]));
            if (cx < CropLeft + 60 || cx > CropLeft + PhotoWidth - 60)
            {
                return [];
            }

            return new Hold[]
            {
                new()
                {
                WallId = wallId,
                WallPanelId = panelId,
                X = (cx - CropLeft) / PhotoWidth,
                Y = cy / PhotoHeight,
                Radius = points.Max(p => Math.Abs(p[0] - cx)) / PhotoWidth,
                ShapePoints = [.. points.Select(p => new ShapePoint { Dx = (p[0] - cx) / PhotoWidth, Dy = (p[1] - cy) / PhotoHeight })],
                },
            };
        })];

    // Many small holds without an outline, so that the heat map has something to show all over the wall.
    private static List<Hold> SmallHolds(Guid wallId, Guid panelId)
    {
        var random = new Random(3);
        return [.. Enumerable.Range(0, 110).Select(i => new Hold
        {
            WallId = wallId,
            WallPanelId = panelId,
            X = 0.05 + (i % 10 * 0.092) + (random.NextDouble() * 0.06),
            Y = 0.05 + (i / 10 * 0.082) + (random.NextDouble() * 0.05),
            Radius = 0.03,
        })];
    }

    private static List<Boulder> AddBoulders(BlocwerkDbContext db, Guid wallId, Guid setterId, List<Hold> holds, List<Hold> small)
    {
        var random = new Random(11);

        // Weighted by how near a hold is to one of the hot places: some are on half the boulders, many on one or two.
        double Weight(Hold h) => 0.04 + Hot.Sum(p => Math.Exp(-(Math.Pow(h.X - p.X, 2) + Math.Pow(h.Y - p.Y, 2)) / 0.006));
        var up = holds.OrderBy(h => h.Y).ToList();
        var spread = Enumerable.Range(0, Math.Min(12, up.Count)).Select(n => up[n * up.Count / Math.Min(12, up.Count)]).ToList();
        var boulders = new List<Boulder>();
        for (var i = 0; i < Names.Length; i++)
        {
            var boulder = new Boulder
            {
                WallId = wallId, Name = Names[i], Grade = Grades[(i * 4) % Grades.Length], CreatedByUserId = setterId,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-(Names.Length - i) * 9),
                Styles = i % 3 == 0 ? BoulderStyle.None : (BoulderStyle)(1 << (i % 6)),
                HoldTypes = i % 2 == 0 ? (BoulderHoldType)(1 << (i % 5)) : BoulderHoldType.None,
            };
            var chosen = (Names[i] == Pictured
                    ? spread
                    : small.OrderBy(h => -Math.Log(random.NextDouble()) / Weight(h)).Take(9).ToList())
                .OrderByDescending(h => h.Y).ToList();
            db.Boulders.Add(boulder);
            db.BoulderHolds.AddRange(chosen.Select((hold, n) => new BoulderHold
            {
                BoulderId = boulder.Id,
                HoldId = hold.Id,
                Type = n is 2 or 3 ? HoldType.Start : n == chosen.Count - 1 ? HoldType.Top : HoldType.Normal,
                Usage = n < 2 ? HoldUsage.FootOnly : n == 6 || n == 9 ? HoldUsage.HandOnly : HoldUsage.HandAndFoot,
            }));
            boulders.Add(boulder);
        }

        db.BoulderFavorites.AddRange(boulders.Take(2).Select(b => new BoulderFavorite { BoulderId = b.Id, UserId = setterId }));
        db.BoulderProjects.AddRange(boulders.Skip(6).Take(3).Select(b => new BoulderProject { BoulderId = b.Id, UserId = setterId }));
        return boulders;
    }
}
