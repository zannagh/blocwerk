// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Tests.Gyms;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A gym with an open and a closed section, a hidden gym and another one. In the open section a boulder that stands, one whose
/// place lies outside the section, and a draft, an archived one, one taken down and one reported; people commented, filmed, logged and set.
/// </summary>
internal sealed class PublicGymWorld
{
    /// <summary>What no stranger may read: the names of boulders and sections that are not to be seen, and what people wrote.</summary>
    public static readonly string[] Unseen =
        ["Draft one", "Archived one", "Taken one", "Reported one", "Shut one", "Shut room", "Hidden one", "Cellar", "Kellerwand", "Secret beta", "Uwe Unshared", "owner-of-", "secret-file"];

    private PublicGymWorld()
    {
    }

    public User Climber { get; private set; } = null!;

    public User Owner { get; private set; } = null!;

    public Guid GymId { get; private set; }

    public Guid SectionId { get; private set; }

    public Guid ShutSectionId { get; private set; }

    public Guid Red { get; private set; }

    public Guid Outside { get; private set; }

    public (Guid Draft, Guid Archived, Guid Taken, Guid Reported, Guid Shut) Gone { get; private set; }

    public (Guid Gym, Guid Section, Guid Boulder) Hidden { get; private set; }

    public (Guid Gym, Guid Section, Guid Boulder) Other { get; private set; }

    public Guid FloorId { get; } = Guid.NewGuid();

    /// <param name="h">The database.</param>
    /// <param name="name">Stands in every free text a stranger reads: gym, address, section, boulder, rule, floor and label.</param>
    public static async Task<PublicGymWorld> CreateAsync(WallTestHarness h, string name = "")
    {
        var world = new PublicGymWorld { Climber = await GymKit.AccountAsync(h, "Uwe Unshared") };
        (world.GymId, world.Owner) = await GymKit.GymAsync(h, "Blockhaus", (world.Climber, GymRole.Moderator));
        var (hidden, hiddenOwner) = await GymKit.GymAsync(h, "Kellerwand");
        var (other, otherOwner) = await GymKit.GymAsync(h, "Zweite");
        await using var db = h.CreateContext();
        var gym = db.Gyms.Single(g => g.Id == world.GymId);
        (gym.Name, gym.Address) = (gym.Name + name, gym.Address + name);
        db.Gyms.Single(g => g.Id == hidden).IsHidden = true;

        Guid Section(Guid gymId, User owner, string called, bool open = true)
        {
            var wall = new Wall { Name = called, Kind = WallKind.Section, GymId = gymId, OwnerId = owner.Id, UnderMaintenance = true, IsActive = open };
            db.Walls.Add(wall);
            return wall.Id;
        }

        Guid Boulder(Guid section, string called, Action<Boulder>? change = null)
        {
            var boulder = new Boulder
            {
                WallId = section, Name = called, CreatedByUserId = world.Climber.Id, Grade = "6A", HoldColor = "red",
                SetOn = new DateOnly(2026, 12, 20), PlanX = 3, PlanY = 4,
            };
            change?.Invoke(boulder);
            db.Boulders.Add(boulder);
            return boulder.Id;
        }

        world.SectionId = Section(world.GymId, world.Owner, "Cave" + name);
        world.ShutSectionId = Section(world.GymId, world.Owner, "Shut room", open: false);
        world.Red = Boulder(world.SectionId, "Red one" + name, b => b.CustomRule = "No arete" + name);
        world.Outside = Boulder(world.SectionId, "Far one", b => (b.SetOn, b.HoldColor, b.PlanX, b.PlanY) = (null, "blue", 19, 19));
        world.Gone = (
            Boulder(world.SectionId, "Draft one", b => b.IsDraft = true),
            Boulder(world.SectionId, "Archived one", b => b.IsArchived = true),
            Boulder(world.SectionId, "Taken one", b => b.TakenDown = BoulderTakeDown.ByGym),
            Boulder(world.SectionId, "Reported one", b => (b.SetOn, b.HoldColor) = (new DateOnly(2026, 12, 24), "green")),
            Boulder(world.ShutSectionId, "Shut one"));
        var cellar = Section(hidden, hiddenOwner, "Cellar");
        world.Hidden = (hidden, cellar, Boulder(cellar, "Hidden one"));
        var hall = Section(other, otherOwner, "Hall");
        world.Other = (other, hall, Boulder(hall, "Other one"));

        // One nobody has decided about yet, and one that was dismissed: that boulder is shown.
        ContentReport Report(Guid boulder, ReportStatus status) =>
            new() { WallId = world.SectionId, ReporterId = world.Owner.Id, TargetKind = ReportTargetKind.Boulder, TargetId = boulder, Status = status };
        db.AddRange(Report(world.Gone.Reported, ReportStatus.Open), Report(world.Red, ReportStatus.Dismissed));

        db.Add(new BoulderComment { BoulderId = world.Red, UserId = world.Climber.Id, Text = "Secret beta" });
        db.Add(new BetaVideo { BoulderId = world.Red, UploadedByUserId = world.Climber.Id, ContentType = "video/mp4", FileName = "secret-file.mp4" });
        db.Add(new Attempt { BoulderId = world.Red, UserId = world.Climber.Id, Type = AttemptType.Flash });
        db.Add(new BoulderSetter { BoulderId = world.Red, UserId = world.Climber.Id });

        var floor = new GymMapFloor(
            world.FloorId, "Ground" + name, 20, 20, [new(0, 0), new(20, 0), new(20, 20), new(0, 20)], [new(Guid.NewGuid(), [new(1, 19), new(9, 19)])],
            [new(world.SectionId, null, GymMapKit.Square(side: 16)), new(world.ShutSectionId, null, GymMapKit.Square(side: 2))],
            [new(Guid.NewGuid(), "Entrance" + name, 10, 18)]);
        db.GymPlans.Add(new GymPlan { GymId = world.GymId, PublishedNumber = 1, Revision = 1 });
        db.GymPlanVersions.Add(new GymPlanVersion
        {
            GymId = world.GymId, Number = 1, Summary = "First map", PublishedById = world.Owner.Id,
            Content = JsonSerializer.Serialize(new GymMapDocument([floor]), JsonSerializerOptions.Web),
        });
        await db.SaveChangesAsync();
        return world;
    }

    /// <summary>The gym says "Red one" is dynamic with a heel hook; a climber votes it power and crimpy.</summary>
    public async Task NameAndVoteAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var red = db.Boulders.IgnoreQueryFilters().Single(b => b.Id == Red);
        (red.Styles, red.HoldTypes) = (BoulderStyle.Dynamic, BoulderHoldType.HeelHook);
        db.Add(new BoulderStyleVote { BoulderId = Red, UserId = Climber.Id, Styles = BoulderStyle.Power, HoldTypes = BoulderHoldType.Crimp });
        await db.SaveChangesAsync();
    }

    /// <summary>Fails when the text holds anybody's name or account, or anything a stranger does not see.</summary>
    public void AssertNothingUnseen(string text)
    {
        Assert.All(Unseen, word => Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase));
        var ids = new[] { Climber.Id, Owner.Id, Gone.Draft, Gone.Archived, Gone.Taken, Gone.Reported, Gone.Shut, ShutSectionId, Hidden.Gym };
        Assert.All(ids, id => Assert.DoesNotContain(id.ToString(), text, StringComparison.OrdinalIgnoreCase));
    }
}
