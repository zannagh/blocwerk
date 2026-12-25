// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a map may say about removed sections, and how publishing words it.</summary>
public sealed class GymMapRemovalRulesTests
{
    private static readonly Guid Gone = Guid.NewGuid();
    private static readonly Guid Kept = Guid.NewGuid();

    [Fact]
    public void RemovalsAreRefused_Twice_OrIntoARemovedSection_AndLeftOutWhenNone()
    {
        Assert.Equal(GymMapRules.SameSectionMessage, Refused(new(Gone, null), new(Gone, null)));
        Assert.Equal(GymMapRules.RemovedTargetMessage, Refused(new GymMapRemoval(Gone, Gone)));
        Assert.Equal(GymMapRules.RemovedTargetMessage, Refused(new(Gone, Kept), new(Kept, null)));
        Assert.Equal(GymMapService.SectionMessage, Refused(new GymMapRemoval(Guid.Empty, null)));
        Assert.Null(GymMapRules.Check(GymMapKit.Map() with { Removed = [] }).Removed);
    }

    [Theory]
    [InlineData(0, false, "is closed")]
    [InlineData(1, false, "1 boulder goes to the archive")]
    [InlineData(9, false, "9 boulders go to the archive")]
    [InlineData(9, true, "9 boulders go to “Cave”")]
    public void Changes_SayWhereTheBouldersGo(int count, bool moved, string words)
    {
        var names = new Dictionary<Guid, string> { [Gone] = "Slab", [Kept] = "Cave" };
        var before = GymMapKit.Map(GymMapKit.Section(Gone));
        var after = new GymMapDocument([before.Floors[0] with { Sections = [] }], [new(Gone, moved ? Kept : null)]);

        var changes = GymMapChanges.Between(before, after, names, new Dictionary<Guid, int> { [Gone] = count });

        Assert.Equal(new GymMapChange(GymMapChangeKind.Removed, "Slab", words), Assert.Single(changes));
    }

    private static string Refused(params GymMapRemoval[] removals) =>
        Assert.Throws<UserFacingException>(() => GymMapRules.Check(GymMapKit.Map() with { Removed = removals })).Message;
}
