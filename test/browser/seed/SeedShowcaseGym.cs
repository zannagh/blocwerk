// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The showcase climber's made-up gym for the map picture: six sections on the ground floor with a boulder every few
/// steps along their walls, some new this week, and a second floor. The climber has sent some in each section.
/// </summary>
internal static class SeedShowcaseGym
{
    public const string Name = "Hafenwerk";

    private static readonly string[] Sent = ["Slab", "Cave", "Comp wall", "Overhang", "Island"];

    public static Guid Add(BlocwerkDbContext db, User climber)
    {
        var gym = SeedGymMap.Publish(db, climber.Id, Name, "Kaistrasse 4, 24103 Kiel", section =>
        [
            SeedGymMap.Floor("Ground floor", 13, "0.3,0.3 9.7,0.3 9.7,12.7 0.3,12.7", [],
            [
                section("Slab", 8, 3, "0.3,0.3 4.7,0.3 4.7,2 0.3,2"), section("Comp wall", 9, 9, "5.3,0.3 9.7,0.3 9.7,2 5.3,2"),
                section("Cave", 12, 40, "0.3,3.2 2.8,3.2 3,8.8 0.3,9.2"), section("Island", 6, 2, "4,5.2 6,5 6.3,7.8 5,8.4 3.9,7.8"),
                section("Overhang", 13, 20, "7.2,3.2 9.7,3.2 9.7,9.2 7.2,8.8"), section("Traverse", 10, 15, "2,10.8 8,10.8 8,12.7 2,12.7"),
            ],
            [("Entrance", 1.4, 10.2), ("Bar", 8.6, 10.2)], 10),
            SeedGymMap.Floor("Upper floor", 13, "0.3,0.3 9.7,0.3 9.7,12.7 0.3,12.7", [],
                [section("Kids", 8, 30, "0.3,0.3 6,0.3 6,3 0.3,3"), section("Balcony", 10, 6, "6,6 9.7,6 9.7,12.7 6,12.7")], [], 10),
        ]);
        db.GymFavourites.Add(new GymFavourite { GymId = gym.Id, UserId = climber.Id });
        climber.PrefersUsualScaleInGyms = true;
        foreach (var name in Sent)
        {
            var some = db.Boulders.Local.Where(b => b.WallId == gym.Sections[name]).OrderBy(b => b.CreatedAt).Take(3 + (name.Length % 5));
            db.Attempts.AddRange(some.Select(b => new Attempt { BoulderId = b.Id, UserId = climber.Id, Type = AttemptType.Send, Timestamp = DateTimeOffset.UtcNow.AddDays(-30) }));
        }

        return gym.Id;
    }
}
