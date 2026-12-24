// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A gym full of boulders, for the pages of its sections: Hugo runs it and is named in gyms, Finn climbs there. Every section was set on days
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
    /// <param name="owner">Who runs it.</param>
    /// <param name="climberId">Who climbs there.</param>
    /// <param name="otherId">Somebody who climbed and wrote there, under a made-up name, and is barred now.</param>
    /// <param name="filmer">Somebody who is named in gyms and has a clip there.</param>
    /// <returns>The gym's id and its sections' by name.</returns>
    public static SeededGym Add(BlocwerkDbContext db, User owner, Guid climberId, Guid otherId, User filmer)
    {
        var ownerId = owner.Id;
        (owner.SharesInfoInGyms, filmer.SharesInfoInGyms) = (true, true);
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
        AddTalk(db, cave[4].Id, ownerId, otherId);
        db.BetaVideos.Add(Clip(cave[5].Id, filmer.Id, DateTimeOffset.UtcNow.AddDays(-1)));
        var closed = new Wall { Name = "Old hall", Kind = WallKind.Section, GymId = gym.Id, OwnerId = ownerId, IsActive = false, UnderMaintenance = true };
        db.Walls.Add(closed);
        AddSet(db, closed.Id, ownerId, 1, 200, shift: 2, archived: false);
        db.GymBars.Add(new GymBar { GymId = gym.Id, UserId = otherId, BarredById = ownerId });
        AddReports(db, ids["Cave"], ids["Comp wall"], climberId, otherId);
        var takenDown = db.Boulders.Local.First(b => b.WallId == ids["Kids"]);
        takenDown.TakenDown = BoulderTakeDown.ByGym;
        return new SeededGym(gym.Id, gym.Name, ids, new()
        {
            ["climbed"] = cave[4].Id,
            ["fresh"] = cave[0].Id,
            ["filmed"] = cave[5].Id,
            ["archived"] = db.Boulders.Local.First(b => b.WallId == ids["Slab"] && b.IsArchived).Id,
            ["closed"] = db.Boulders.Local.Single(b => b.WallId == closed.Id).Id,
            ["takenDown"] = takenDown.Id,
        });
    }

    /// <summary>
    /// Seeds gyms that nobody added a section to yet, for the walk that adds one and fills it (gym-adding). One for each
    /// browser, width and try: what a try that broke off leaves behind would count in the next one.
    /// </summary>
    /// <param name="db">The seed's context.</param>
    /// <param name="ownerId">Who runs them.</param>
    /// <returns>The gyms' ids by "browser-width-try", the first try being 0.</returns>
    public static Dictionary<string, Guid> AddEmpty(BlocwerkDbContext db, Guid ownerId)
    {
        var ids = new Dictionary<string, Guid>();
        foreach (var browser in new[] { "chromium", "webkit" })
        {
            foreach (var width in new[] { 390, 1280 })
            {
                // As many as playwright.config.mjs allows in CI: one try and one retry.
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var gym = new Gym { Name = "Blockkeller", Address = $"Werkstrasse {ids.Count + 1}, 86150 Augsburg", OwnerId = ownerId };
                    db.Gyms.Add(gym);
                    db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = ownerId, Role = GymRole.Admin });
                    ids.Add($"{browser}-{width}-{attempt}", gym.Id);
                }
            }
        }

        return ids;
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

    // Two comments and a clip, by somebody with a name and somebody without one.
    private static void AddTalk(BlocwerkDbContext db, Guid boulderId, Guid ownerId, Guid otherId)
    {
        var at = DateTimeOffset.UtcNow.AddDays(-2);
        db.BoulderComments.Add(new BoulderComment { BoulderId = boulderId, UserId = ownerId, Text = "Try the left heel on the big volume, then it is only one hard move.", CreatedAt = at });
        db.BoulderComments.Add(new BoulderComment { BoulderId = boulderId, UserId = otherId, Text = "Harder than it looks!", CreatedAt = at.AddHours(5) });

        // Barred by now: what they left stays, and they can take it back.
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = otherId, Type = AttemptType.Send, Timestamp = at });
        db.BoulderRatings.Add(new BoulderRating { BoulderId = boulderId, UserId = otherId, Stars = 3 });
        db.GradeVotes.Add(new GradeVote { BoulderId = boulderId, UserId = otherId, Grade = "6A" });
        db.BetaVideos.Add(Clip(boulderId, ownerId, at));
    }

    private static BetaVideo Clip(Guid boulderId, Guid uploaderId, DateTimeOffset at) => new()
    {
        BoulderId = boulderId,
        UploadedByUserId = uploaderId,
        ContentType = "video/mp4",
        Thumbnail = SeedImages.Jpeg(320, 180, 42),
        EncodingStatus = BetaVideoEncodingStatus.Ready,
        MetadataRemovedAt = at,
        CreatedAt = at,
    };

    // For the gym's team to handle: a comment and a boulder, both by the climber who is barred.
    private static void AddReports(BlocwerkDbContext db, Guid sectionId, Guid boulderSectionId, Guid reporterId, Guid otherId)
    {
        var comment = db.BoulderComments.Local.Single(c => c.UserId == otherId);
        db.ContentReports.Add(new ContentReport
        {
            TargetKind = ReportTargetKind.Comment, TargetId = comment.Id, TargetUserId = otherId, ReporterId = reporterId, WallId = sectionId,
            Reason = ReportReason.Spam, Note = "Says this under every boulder.", Snapshot = comment.Text, CreatedAt = DateTimeOffset.UtcNow.AddHours(-3),
        });
        var boulder = new Boulder { WallId = boulderSectionId, CreatedByUserId = otherId, Name = "Worst setter ever", Grade = "6A", HoldColor = "green" };
        db.Boulders.Add(boulder);
        db.ContentReports.Add(new ContentReport
        {
            TargetKind = ReportTargetKind.Boulder, TargetId = boulder.Id, TargetUserId = otherId, ReporterId = reporterId, WallId = boulderSectionId,
            Reason = ReportReason.Offensive, Snapshot = boulder.Name, CreatedAt = DateTimeOffset.UtcNow.AddHours(-20),
        });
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
