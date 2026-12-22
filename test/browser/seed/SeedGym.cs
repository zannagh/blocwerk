// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A gym full of boulders, for the pages of its sections: Hugo runs it, Finn climbs there. Every section was set on days
/// of its own, some boulders have a name and a rule and most are called by their colour, one section has an archive, one
/// was just stripped and holds nothing.
/// </summary>
internal static class SeedGym
{
    public const string Name = "Boulderhalle Nord";

    private static readonly string[] Grades = ["4", "5", "5+", "6A", "6A+", "6B", "6B+", "6C", "6C+", "7A", "7A+", "7B"];

    private static readonly string[] Colors = ["yellow", "green", "blue", "red", "black", "white", "purple", "orange", "pink", SectionColors.Several];

    /// <summary>Seeds the gym with its sections and boulders.</summary>
    /// <param name="db">The seed's context.</param>
    /// <param name="ownerId">Who runs it.</param>
    /// <param name="climberId">Who climbs there.</param>
    /// <returns>The gym's id and its sections' by name.</returns>
    public static SeededGym Add(BlocwerkDbContext db, Guid ownerId, Guid climberId)
    {
        var gym = new Gym { Name = Name, Address = "Hafenstrasse 12, 20457 Hamburg", OwnerId = ownerId };
        db.Gyms.Add(gym);
        db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = ownerId, Role = GymRole.Admin });

        // Name, boulders per set, and how many days ago each set was.
        (string Name, int[] Sets, int[] DaysAgo)[] sections =
        [
            ("Slab", [6, 5], [4, 32]), ("Overhang", [9, 6], [11, 46]), ("Cave", [8], [18]), ("Comp wall", [5], [2]),
            ("Island", [7, 7, 3], [8, 25, 60]), ("Kids", [6], [39]), ("Vertical left of the entrance", [0], [0]),
        ];
        var ids = new Dictionary<string, Guid>();
        for (var i = 0; i < sections.Length; i++)
        {
            var section = new Wall { Name = sections[i].Name, Kind = WallKind.Section, GymId = gym.Id, OwnerId = ownerId, UnderMaintenance = true };
            db.Walls.Add(section);
            ids[section.Name] = section.Id;
            for (var set = 0; set < sections[i].Sets.Length; set++)
            {
                AddSet(db, section.Id, ownerId, sections[i].Sets[set], sections[i].DaysAgo[set], shift: (i * 3) + set, archived: false);
            }
        }

        AddSet(db, ids["Slab"], ownerId, 4, 70, shift: 5, archived: true);
        var cave = db.Boulders.Local.Where(b => b.WallId == ids["Cave"]).ToList();
        AddClimbs(db, cave[4].Id, ownerId, climberId);
        return new SeededGym(gym.Id, gym.Name, ids, new() { ["climbed"] = cave[4].Id, ["fresh"] = cave[0].Id });
    }

    // The climber got it on the third go and finds it good; the person who runs the gym rated it too.
    private static void AddClimbs(BlocwerkDbContext db, Guid boulderId, Guid ownerId, Guid climberId)
    {
        var at = DateTimeOffset.UtcNow.AddDays(-3);
        AttemptType[] goes = [AttemptType.Attempt, AttemptType.Attempt, AttemptType.Send];
        db.Attempts.AddRange(goes.Select((type, i) => new Attempt { BoulderId = boulderId, UserId = climberId, Type = type, Timestamp = at.AddMinutes(7 * i) }));
        db.BoulderRatings.Add(new BoulderRating { BoulderId = boulderId, UserId = climberId, Stars = 5 });
        db.BoulderRatings.Add(new BoulderRating { BoulderId = boulderId, UserId = ownerId, Stars = 4 });
    }

    private static void AddSet(BlocwerkDbContext db, Guid sectionId, Guid setterId, int count, int daysAgo, int shift, bool archived)
    {
        var at = DateTimeOffset.UtcNow.AddDays(-daysAgo);
        for (var i = 0; i < count; i++)
        {
            var color = Colors[(i + shift) % Colors.Length];
            db.Boulders.Add(new Boulder
            {
                WallId = sectionId,
                CreatedByUserId = setterId,
                Name = i switch { 1 => "Kante links", 4 => "Mantle and go", _ => SectionColors.Name(color) },
                Grade = Grades[((i * 5) + shift) % Grades.Length],
                HoldColor = color,
                SetOn = DateOnly.FromDateTime(at.UtcDateTime),
                CreatedAt = at.AddMinutes(-i),
                CustomRule = i == 4 ? "Without the edge" : null,
                IsArchived = archived,
                ArchivedAt = archived ? at.AddDays(30) : null,
            });
        }
    }
}
