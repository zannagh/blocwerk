// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Which made-up names are given around a wall (<see cref="GuestNameParts"/>): always the same few of the pool.</summary>
public sealed class GuestNamePartsTests
{
    private const int Visits = 90;

    private readonly GuestNameParts parts = new(new FixedPartitionKey(1));

    [Fact]
    public void APart_StaysTheSame_AndNeitherAnotherPlaceNorAnotherKeyHasIt()
    {
        var part = Of(parts, "gym:1");

        Assert.Equal((GuestNameParts.FirstNames, GuestNameParts.LastNames), (part.First.Distinct().Count(), part.Last.Distinct().Count()));
        Assert.Subset(GuestNamePool.First.ToHashSet(), part.First.ToHashSet());
        Assert.Subset(GuestNamePool.Last.ToHashSet(), part.Last.ToHashSet());
        Assert.Equal(part.First, Of(new GuestNameParts(new FixedPartitionKey(1)), "gym:1").First);
        Assert.NotEqual(part.First.Order(), Of(parts, "gym:2").First.Order());
        Assert.NotEqual(part.First.Order(), Of(new GuestNameParts(new FixedPartitionKey(2)), "gym:1").First.Order());
    }

    /// <summary>Over many places every name is left out about as often as any other.</summary>
    [Fact]
    public void EveryName_IsMissingInMostPlaces()
    {
        var places = Enumerable.Range(1, 600).Select(i => Of(parts, $"owner:{i}").First).ToList();

        Assert.All(GuestNamePool.First, n => Assert.InRange(places.Count(p => p.Contains(n)), 130, 270));
    }

    [Fact]
    public async Task BoardsOfOneGym_ItsSections_AndHomeWallsOfOneOwner_HaveOnePartEach()
    {
        using var h = new WallTestHarness();
        var owner = await GymKit.AccountAsync(h, "owner@parts");
        var other = await GymKit.AccountAsync(h, "other@parts");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        Wall[] walls = [Home(owner), Home(owner), Home(other), InGym(owner), InGym(other), Section("Cave"), Section("Slab")];
        await using var db = h.CreateContext();
        db.AddRange(walls.AsEnumerable());
        await db.SaveChangesAsync();

        var first = new List<string>();
        foreach (var wall in walls)
        {
            first.Add(string.Join(' ', (await parts.OfAsync(db, wall.Id)).First));
        }

        Assert.Equal(first[0], first[1]);
        Assert.Equal(first[3], first[4]);
        Assert.Equal(first[5], first[6]);
        Assert.Equal(4, first.Distinct().Count());

        Wall Home(User by) => new() { Name = "Home", OwnerId = by.Id };
        Wall InGym(User by) => new() { Name = "Hall", OwnerId = by.Id, GymId = gymId };
        Wall Section(string name) => new() { Name = name, OwnerId = owner.Id, GymId = gymId, Kind = Enums.WallKind.Section, UnderMaintenance = true };
    }

    /// <summary>Whoever is around one wall keeps their name from coming up on every wall that shares the part.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANameAroundOneWall_ComesUpOnNoWallOfThePart(bool inGym)
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        Wall[] walls = [.. Enumerable.Range(1, 2).Select(i => new Wall { Name = $"Wall {i}", OwnerId = owner.Id, GymId = inGym ? gymId : null })];
        await using var db = h.CreateContext();
        db.AddRange(walls.AsEnumerable());
        await db.SaveChangesAsync();
        var name = (await parts.OfAsync(db, walls[0].Id)).First[0];
        var somebody = await GymKit.AccountAsync(h, $"{name} Huber");
        db.WallMembers.Add(new WallMember { WallId = walls[0].Id, UserId = somebody.Id, Role = Enums.WallRole.Member });
        await db.SaveChangesAsync();

        foreach (var wall in walls)
        {
            var part = await parts.OfAsync(db, wall.Id);
            var stranger = new GuestPerson(Guid.NewGuid(), "Xaver Moser", [], GuestShowing.MadeUp);
            var seen = Enumerable.Range(0, 400).Select(_ => new GuestVisit().Meet([stranger], part).Of(stranger.Id)!.Name.Split(' ')[0]).ToHashSet();

            Assert.Contains(name, part.First);
            Assert.DoesNotContain(name, seen);
            Assert.True(seen.Count > 10);
        }
    }

    [Fact]
    public async Task AHiddenAccount_ThatOnlyClimbedAtOneWall_KeepsItsNameFromBoth()
    {
        using var h = new WallTestHarness();
        await HiddenAccountAsync(h);
    }

    /// <summary>The name of an account on the hidden list, with one climb and no membership, comes up at neither wall of the owner.</summary>
    internal static async Task HiddenAccountAsync(WallTestHarness h)
    {
        var parts = new GuestNameParts(new FixedPartitionKey(1));
        var owner = await GymKit.AccountAsync(h, "owner");
        Wall[] walls = [new() { Name = "One", OwnerId = owner.Id }, new() { Name = "Two", OwnerId = owner.Id }];
        var boulder = new Boulder { WallId = walls[0].Id, Name = "Red one", CreatedByUserId = owner.Id };
        await using (var db = h.CreateContext())
        {
            db.AddRange(walls.AsEnumerable());
            db.Add(boulder);
            await db.SaveChangesAsync();
        }

        await using var before = h.RootContextFactory.CreateDbContext();
        var name = (await parts.OfAsync(before, walls[0].Id)).First[0];
        var listed = await GymKit.AccountAsync(h, $"{name} Huber");
        await using (var db = h.CreateContext())
        {
            db.Add(new Attempt { BoulderId = boulder.Id, UserId = listed.Id, Type = Enums.AttemptType.Flash, Timestamp = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [listed.Id];
        await using var root = h.RootContextFactory.CreateDbContext();
        foreach (var wall in walls)
        {
            var part = await parts.OfAsync(root, wall.Id);
            var stranger = new GuestPerson(Guid.NewGuid(), "Xaver Moser", [], GuestShowing.MadeUp);
            var people = (await GuestPeopleQueries.LoadAsync(root, wall.Id, viewerId: null, default)).Append(stranger).ToList();
            var seen = Enumerable.Range(0, 400).Select(_ => new GuestVisit().Meet(people, part).Of(stranger.Id)!.Name.Split(' ')[0]).ToHashSet();

            Assert.DoesNotContain(name, seen);
            Assert.True(seen.Count > 10);
            Assert.False(root.ShowHiddenAccounts);
        }
    }

    [Fact]
    public void TheAppsReaders_UseTheRegisteredParts_AndEachWallHasItsOwnVisit()
    {
        using var h = new WallTestHarness();
        var services = new ServiceCollection();
        services.AddSingleton<ICachePartitionKey>(new FixedPartitionKey(3));
        services.AddSingleton<RootDbContextFactory>(h.RootContextFactory);
        services.AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On));
        services.AddScoped(_ => VisitorContentWorld.Nobody());
        services.AddScoped(_ => Substitute.For<IKioskContext>());
        services.AddGuestNames();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        var registered = provider.GetRequiredService<GuestNameParts>();
        var reader = scope.ServiceProvider.GetRequiredService<PublicGuestReader>();
        var (one, other) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.Same(registered, reader.NameParts);
        Assert.Same(registered, scope.ServiceProvider.GetRequiredService<SectionNames>().NameParts);
        Assert.Same(reader.VisitOf(one), reader.VisitOf(one));
        Assert.NotSame(reader.VisitOf(one), reader.VisitOf(other));
    }

    [Fact]
    public async Task HoweverOftenAPublicWallIsVisited_OnlyTheNamesOfItsPartComeUp()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-1));
        await w.CommentAsync(w.Hidden, "a real comment");
        await using var db = w.Harness.CreateContext();
        var part = await parts.OfAsync(db, w.Harness.WallId);

        var seen = new HashSet<string>();
        for (var i = 0; i < Visits; i++)
        {
            var reader = new PublicGuestReader(
                new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On),
                w.Harness.RootContextFactory,
                VisitorContentWorld.Nobody(),
                Substitute.For<IKioskContext>(),
                nameParts: parts);
            seen.Add(Assert.Single((await reader.BoulderAsync(w.Harness.WallId, w.BoulderId))!.Comments).Author.Name);
        }

        AssertFrom(part, seen);
    }

    [Fact]
    public async Task HoweverManySessionsReadASection_OnlyTheNamesOfTheGymsPartComeUp()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (writer, reader) = (await GymKit.AccountAsync(h, "writer"), await GymKit.AccountAsync(h, "reader"));
        await new ClimberKit(h, writer).Comments.AddCommentAsync(w.BoulderId, "a real comment");

        var seen = new HashSet<string>();
        for (var i = 0; i < Visits; i++)
        {
            var kit = new ClimberKit(h, reader, names: new SectionNames(parts));
            seen.Add(Assert.Single((await kit.Comments.GetCommentsAsync(w.BoulderId)).Items).User.Name);
        }

        AssertFrom(Of(parts, $"section:{w.GymId:N}"), seen);
    }

    private static GuestNamePart Of(GuestNameParts from, string place) => from.Of(place, new HashSet<string>());

    private static void AssertFrom(GuestNamePart part, HashSet<string> seen)
    {
        var names = seen.Select(n => n.Split(' ', 2)).ToList();
        Assert.True(names.Select(n => n[0]).Distinct().Count() > 5, "the names are drawn anew");
        Assert.All(names, n => Assert.Contains(n[0], part.First));
        Assert.All(names, n => Assert.Contains(n[1], part.Last));
    }
}
