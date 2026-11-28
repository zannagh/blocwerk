// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.View3D;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>A seeded wall with a 3D model, a plain member, and the 3D session store and token on a hand-moved clock.</summary>
internal sealed class View3DSessionFixture
{
    private View3DSessionFixture(WallTestHarness harness, User member, MutableTestClock clock)
    {
        Harness = harness;
        Member = member;
        Clock = clock;
        Store = new View3DSessionStore(harness.DbContextFactory, NullLogger<View3DSessionStore>.Instance, clock);
        Tokens = new View3DSessionToken(Protection);
    }

    public static IDataProtectionProvider Protection { get; } = new EphemeralDataProtectionProvider();

    public WallTestHarness Harness { get; }

    public User Member { get; }

    public MutableTestClock Clock { get; }

    public View3DSessionStore Store { get; }

    public View3DSessionToken Tokens { get; }

    public Guid WallId => Harness.WallId;

    public static async Task<View3DSessionFixture> CreateAsync(WallTestHarness harness, bool withGeometry = true)
    {
        await Wall3DViewAccessTests.SeedAsync(harness, withGeometry);
        await using var db = harness.CreateContext();
        var member = new User { Identifier = "member@test", DisplayName = "Member" };
        db.Users.Add(member);
        db.WallMembers.Add(new WallMember { WallId = harness.WallId, UserId = member.Id, Role = WallRole.Member });
        await db.SaveChangesAsync();
        return new View3DSessionFixture(harness, member, new MutableTestClock(DateTimeOffset.UtcNow));
    }

    /// <summary>Makes a link for <see cref="Member"/>, signed with <see cref="Tokens"/>.</summary>
    public Task<View3DSessionLink?> CreateAsync(Guid? boulderId = null, Guid? wallId = null) =>
        Store.CreateAsync(
            Member.Id,
            wallId ?? WallId,
            boulderId,
            (linkId, redeemBy) => Tokens.Issue(new View3DSessionClaims(linkId, Member.Id, wallId ?? WallId, boulderId, redeemBy)));

    /// <summary>Takes <see cref="Member"/> off the wall, as removing them does.</summary>
    public async Task RemoveMemberAsync()
    {
        await using var db = Harness.CreateContext();
        db.WallMembers.RemoveRange(db.WallMembers.Where(m => m.UserId == Member.Id));
        await db.SaveChangesAsync();
    }
}
