// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Gyms of Hugo's with a published map: "floors" has two drawn floors, one with nothing drawn on it and one section on no floor;
/// "one" has a single floor and a section with a long name; "empty" has a drawn hall without a section in it.
/// </summary>
internal static class SeedGymMap
{
    private static readonly string[] Colors = ["yellow", "green", "blue", "red", "black", "white", "purple", "orange", "pink"];

    public static Dictionary<string, SeededGym> Add(BlocwerkDbContext db, Guid ownerId) => new()
    {
        ["floors"] = Publish(db, ownerId, "Old Sawmill", "Saegeweg 3, 79098 Freiburg", Sawmill),
        ["one"] = Publish(db, ownerId, "Barn", "Feldweg 8, 79100 Freiburg", section =>
        [
            Floor("Hall", 20, "1,1 25,1 25,19 1,19", ["17,19 17,14"],
                [
                    section("Competition wall on the far side of the training area", 12, 3, "1,1 14,1 14,6 1,6"),
                    section("Traverse behind the stairs", 4, 20, "21,1 25,1 25,12 21,12"), section("Slab", 7, 50, "1,10 5,10 5,19 1,19"),
                ],
                [("Entrance", 11, 17)]),
        ]),
        ["dense"] = Publish(db, ownerId, "Blockhaus", "Merdinger Weg 6, 79100 Freiburg", Blockhaus),
        ["empty"] = Publish(db, ownerId, "New Hall", "Am Kanal 1, 79102 Freiburg", section =>
        {
            section("Main wall", 5, 4, null);
            return [Floor("Hall", 20, "1,1 25,1 25,19 1,19", [], [], [])];
        }),
    };

    /// <summary>What Tilda did in the Mushroom: she flashed the salmon one, sent the next and tried the third.</summary>
    public static void AddLogs(BlocwerkDbContext db, Guid sectionId, Guid climberId)
    {
        var boulders = db.Boulders.Local.Where(b => b.WallId == sectionId).OrderBy(b => b.HoldColor != "salmon").ThenByDescending(b => b.CreatedAt);
        AttemptType[] results = [AttemptType.Flash, AttemptType.Send, AttemptType.Attempt];
        db.Attempts.AddRange(boulders.Zip(results, (b, type) => new Attempt { BoulderId = b.Id, UserId = climberId, Type = type }));
    }

    /// <summary>
    /// Gyms without a map for the walk that publishes one, each with a section of two boulders: one for each browser, width
    /// and try ("browser-width-try"). No other spec reads them.
    /// </summary>
    public static Dictionary<string, SeededGym> AddForWalks(BlocwerkDbContext db, Guid ownerId)
    {
        var gyms = new Dictionary<string, SeededGym>();
        foreach (var browser in new[] { "chromium", "webkit" })
        {
            foreach (var key in new[] { "390-0", "390-1", "1280-0", "1280-1" })
            {
                var gym = new Gym { Name = "Kletterhalle Nord", Address = $"Hafenweg {gyms.Count + 1}, 23552 Luebeck", OwnerId = ownerId };
                db.Gyms.Add(gym);
                db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = ownerId, Role = GymRole.Admin });
                var ids = new Dictionary<string, Guid>();
                AddSection(db, gym, ids, "Old wall", 2, 5, null);
                gyms.Add($"{browser}-{key}", new SeededGym(gym.Id, gym.Name, ids, []));
            }
        }

        return gyms;
    }

    /// <summary>
    /// Gyms for the walk that draws climbing walls, mats and stairs, one for each browser, width and try: a published map
    /// with a wall line and a section, its one boulder salmon at (6, 9). "visitor" has all three drawn already.
    /// </summary>
    public static Dictionary<string, SeededGym> AddForLayers(BlocwerkDbContext db, Guid ownerId)
    {
        var keys = new[] { "chromium", "webkit" }.SelectMany(b => new[] { "390-0", "390-1", "1280-0", "1280-1" }.Select(k => $"{b}-{k}"));
        var gyms = keys.Select((key, i) => (key, gym: AddLayered(db, ownerId, $"Werksweg {i + 1}", drawn: false))).ToDictionary(g => g.key, g => g.gym);
        gyms["visitor"] = AddLayered(db, ownerId, "Werksweg 20", drawn: true);
        return gyms;
    }

    private static SeededGym AddLayered(BlocwerkDbContext db, Guid ownerId, string address, bool drawn)
    {
        var gym = Publish(db, ownerId, "Kellerwerk", $"{address}, 24103 Kiel", section =>
        {
            var hall = Floor("Hall", 20, "1,1 25,1 25,19 1,19", ["3,17 10,17"], [section("Cellar wall", 0, 90, "3,3 9,2.5 13,4 14,8 11,11 6,10 3.5,7")], []);
            return
            [
                drawn
                    ? hall with
                    {
                        Climbing = [new GymMapArea(Guid.NewGuid(), Points("14,8 11,11 6,10 3.5,7 7,8 10,7"))],
                        Mats = [new GymMapArea(Guid.NewGuid(), Points("15.5,9.5 12.5,12.5 14.5,14.5 17.5,11.5"))],
                        Stairs = [new GymMapStairs(Guid.NewGuid(), 19, 14, 2, 3.6, 90)],
                    }
                    : hall,
            ];
        });
        var day = DateTimeOffset.UtcNow.AddDays(-90);
        db.Boulders.Add(new Boulder
        {
            WallId = gym.Sections["Cellar wall"], CreatedByUserId = ownerId, Name = "Low one", Grade = "6A", HoldColor = "salmon",
            PlanX = 6, PlanY = 9, SetOn = DateOnly.FromDateTime(day.UtcDateTime), CreatedAt = day,
        });
        return gym;
    }

    internal static SeededGym Publish(BlocwerkDbContext db, Guid ownerId, string name, string address, Func<Draw, GymMapFloor[]> floors)
    {
        var gym = new Gym { Name = name, Address = address, OwnerId = ownerId };
        db.Gyms.Add(gym);
        db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = ownerId, Role = GymRole.Admin });
        var ids = new Dictionary<string, Guid>();
        GymMapDocument map = new(floors((section, boulders, daysAgo, points) => AddSection(db, gym, ids, section, boulders, daysAgo, points)));
        db.GymPlans.Add(new GymPlan { GymId = gym.Id, PublishedNumber = 1, Revision = 1 });
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        db.GymPlanVersions.Add(new GymPlanVersion
        {
            GymId = gym.Id, Number = 1, Content = JsonSerializer.Serialize(map, json), Summary = "First map", PublishedById = ownerId,
            PublishedAt = DateTimeOffset.UtcNow,
        });
        return new SeededGym(gym.Id, gym.Name, ids, []);
    }

    // 121 boulders on one small floor (12 x 16), as in a busy gym: its dots would chain and Dach's pill would lie over the number
    // of Traversenwand.
    private static GymMapFloor[] Blockhaus(Draw section) =>
    [
        Floor("Ground floor", 16, "0.5,0.5 11.5,0.5 11.5,15.5 0.5,15.5", [],
            [
                section("Traversenwand", 25, 3, "0.5,0.5 11.5,0.5 11.5,1.8 0.5,1.8"), section("Dach", 18, 6, "5,1.8 7.5,1.8 7.5,3.8 5,3.8"),
                section("Wettkampfwand", 21, 9, "9,5 11.5,5 11.5,11 9,11"), section("Pilz - Links", 18, 14, "1,5 4.5,5 4.5,9.5 1,9.5"),
                section("Pilz - Rechts", 19, 20, "1,10 5,10 5,14 1,14"), section("Hoehle", 14, 30, "1,14 5.5,14 5.5,15.5 1,15.5"),
                section("Kleine Platte", 6, 40, "6,11 8,11 8,12.5 6,12.5"),
            ],
            [("Stairs", 7, 14)], 12),
    ];

    private static GymMapFloor[] Sawmill(Draw section)
    {
        section("Training board", 5, 30, null);
        return
        [
            Floor("Ground floor", 34, "1,1 25,1 25,33 9,33 9,29 1,29", ["18,33 18,28.5", "18,25.5 18,21 25,21"],
                [
                    section("Sawtooth", 9, 2, "1,1 14,1 14,5.5 11,4.6 8.5,6.2 6,8 1,6.5"), section("Comp wall", 11, 9, "14,1 25,1 25,14 19.5,14 19.5,7 14,5.5"),
                    section("Long overhang", 8, 23, "1,6.5 6,8 6,20 1,20"), section("Entrance slab", 7, 40, "1,20 6,20 6,29 1,29"),
                    section("Mushroom", 6, 5, "10.3,12.6 14.6,11.8 16.8,15.5 15.2,20 11,20.6 9,16.5"),
                ],
                [("Entrance", 12.6, 31), ("Bar", 21.5, 24.6), ("Changing", 21.5, 30.4)]),
            Floor("Upstairs", 22, "2,1 25,1 25,21 2,21", ["19,21 19,15.5"],
                [
                    section("Kids' corner", 6, 63, "2,1 10,1 10,7.5 2,7.5"), section("Cave", 8, 1, "13,1 25,1 25,9 17.5,9 13,5.5"),
                    section("Gallery slab", 6, 16, "2,15 14,15 16.5,21 2,21"),
                ],
                [("Stretching", 13, 11.8), ("Stairs", 22, 18.2)]),
            Floor("Roof terrace", 20, null, [], [section("Parapet", 5, 12, null)], []),
        ];
    }

    private static readonly string[] Grades = ["5", "5+", "6A", "6A+", "6B", "6C", "7A"];

    // A section with its boulders, set so many days ago (the older ones earlier still); its place on the map.
    private static GymMapSection AddSection(BlocwerkDbContext db, Gym gym, Dictionary<string, Guid> ids, string name, int boulders, int daysAgo, string? points)
    {
        var ownerId = gym.OwnerId;
        var wall = new Wall { Name = name, Kind = WallKind.Section, GymId = gym.Id, OwnerId = ownerId, UnderMaintenance = true };
        db.Walls.Add(wall);
        ids[name] = wall.Id;
        var shape = points is null ? null : Points(points);
        // The Blockhaus's Hoehle and Kleine Platte are set tight, a boulder every 0.2 of a unit, as a hand-drawn floor has its clumps.
        var tight = gym.Name == "Blockhaus" && name is "Hoehle" or "Kleine Platte";
        var spots = gym.Name == "Old Sawmill" ? Spots(shape, 1.3, 0.8, 0.6) : gym.Name == "Blockhaus" ? Spots(shape, tight ? 0.2 : 0.55, 0.4, 0.25)
            : gym.Name == SeedShowcaseGym.Name ? Spots(shape, 1.0, 0.5, 0.15) : [];
        for (var i = 0; i < boulders; i++)
        {
            // Spread over the section; one in seven has no place.
            var at = spots.Count == 0 || (i + ids.Count) % 7 == 3 ? null : spots[tight ? i % spots.Count : i * spots.Count / boulders];
            var color = Colors[(i + (ids.Count * 3)) % Colors.Length];
            var day = DateTimeOffset.UtcNow.AddDays(-daysAgo - (i >= boulders * 0.6 && daysAgo == 9 ? 21 : 0));
            // For the browser test a colour of its own at a known place; for the map a place outside its section, which must not show.
            if (i == 0 && name is "Mushroom" or "Sawtooth" && gym.Name == "Old Sawmill")
            {
                (color, at) = name == "Mushroom" ? ("salmon", new GymMapPoint(12, 18)) : (color, new GymMapPoint(21, 28));
            }

            db.Boulders.Add(new Boulder
            {
                WallId = wall.Id, CreatedByUserId = ownerId, Name = SectionColors.Name(color), Grade = Grades[((i * 3) + ids.Count) % Grades.Length], HoldColor = color, PlanX = at?.X, PlanY = at?.Y,
                SetOn = DateOnly.FromDateTime(day.UtcDateTime), CreatedAt = day.AddMinutes(-i),
            });
        }

        return new GymMapSection(wall.Id, null, shape);
    }

    // The points of a grid that lie well inside the shape, row by row.
    private static List<GymMapPoint> Spots(GymMapPoint[]? shape, double step, double start, double reach)
    {
        var spots = new List<GymMapPoint>();
        for (var y = start; shape is not null && y < 34; y += step)
        {
            for (var x = start; x < 26; x += step)
            {
                if (new[] { (-reach, 0.0), (reach, 0.0), (0.0, -reach), (0.0, reach) }.All(d => GymMapShape.Contains(shape, x + d.Item1, y + d.Item2)))
                {
                    spots.Add(new GymMapPoint(Math.Round(x, 3), Math.Round(y, 3)));
                }
            }
        }

        return spots;
    }

    private static GymMapPoint[] Points(string pairs) =>
        [.. pairs.Split(' ').Select(p => p.Split(',').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(p => new GymMapPoint(p[0], p[1]))];

    internal static GymMapFloor Floor(string name, double height, string? outline, string[] walls, GymMapSection[] sections, (string Text, double X, double Y)[] labels, double width = 26) =>
        new(Guid.NewGuid(), name, width, height, outline is null ? null : Points(outline),
            [.. walls.Select(w => new GymMapLine(Guid.NewGuid(), Points(w)))], sections,
            [.. labels.Select(l => new GymMapLabel(Guid.NewGuid(), l.Text, l.X, l.Y))]);

    internal delegate GymMapSection Draw(string name, int boulders, int daysAgo, string? points);
}
