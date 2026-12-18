// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The measured angle in the wall document: a segment a scan measured carries it for every class, next to the set
/// angle; a segment no scan measured carries nothing, so a reader of an older document sees the same thing.
/// </summary>
public sealed class WallDocumentMeasuredAngleTests
{
    [Fact]
    public async Task AMeasuredSegment_CarriesItsAngle_ForMembersAndShareLinksAlike()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await AddSegmentAsync(f, "Main wall", angle: 45, measured: 44.26);

        f.Caller = f.Member;
        var member = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);
        f.Caller = null;
        var shared = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall, DataDocumentFixture.ShareToken);

        Assert.All(new[] { member, shared }, d =>
        {
            var segment = Assert.Single(d.Segments);
            Assert.Equal(45, segment.Angle);
            Assert.Equal(44.26, segment.MeasuredAngle);
        });
    }

    [Fact]
    public async Task ThePublic_ReadsTheMeasuredAngleOfAPublicWall_Too()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await AddSegmentAsync(f, "Main wall", angle: 45, measured: 44.26);
        await AddSegmentAsync(f, "Unmeasured", angle: 20, measured: null);
        await using (var db = f.Harness.CreateContext())
        {
            (await db.Walls.FirstAsync(w => w.Id == f.WallId)).IsPublic = true;
            await db.SaveChangesAsync();
        }

        f.Kiosk.IsKiosk.Returns(false);
        f.Caller = null;
        var doc = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);

        Assert.Equal([44.26, null], doc.Segments.OrderBy(s => s.Name).Select(s => s.MeasuredAngle));
    }

    [Fact]
    public async Task ASlab_KeepsItsSign()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await AddSegmentAsync(f, "Slab", angle: 0, measured: -7.96);

        var doc = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);

        Assert.Equal(-7.96, Assert.Single(doc.Segments).MeasuredAngle);
    }

    [Fact]
    public async Task AWallWithoutAScan_HasNoMeasuredAngle_AndTheFieldIsLeftOut()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await AddSegmentAsync(f, "Main wall", angle: 45, measured: null);

        var doc = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);
        var built = await new DataDocumentBuilder(f.Harness.RootContextFactory, f.Harness.WallImageStorage)
            .BuildAsync(f.WallId, DocumentAudience.Members, DataDocumentKinds.Wall, default);

        Assert.Null(Assert.Single(doc.Segments).MeasuredAngle);
        var segment = JsonDocument.Parse(built!.Json).RootElement.GetProperty("segments")[0];
        Assert.False(segment.TryGetProperty("measuredAngle", out _));
        Assert.Equal(45, segment.GetProperty("angle").GetInt32());
    }

    [Fact]
    public async Task TheFieldIsNamedMeasuredAngle_AndCarriesTheStoredValue_InTheBytes()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await AddSegmentAsync(f, "Main wall", angle: 45, measured: 44.26);

        var built = await new DataDocumentBuilder(f.Harness.RootContextFactory, f.Harness.WallImageStorage)
            .BuildAsync(f.WallId, DocumentAudience.Outsider, DataDocumentKinds.Wall, default);

        var segment = JsonDocument.Parse(built!.Json).RootElement.GetProperty("segments")[0];
        Assert.Equal(44.26, segment.GetProperty("measuredAngle").GetDouble());
    }

    [Fact]
    public void ADocumentWithoutTheField_StillReads()
    {
        const string older = """{"id":"00000000-0000-0000-0000-000000000001","name":"Main","kind":"Wall","angle":45,"yaw":0,"sortOrder":0,"points":[]}""";

        var segment = JsonSerializer.Deserialize<WallDocumentSegment>(older, DataDocumentSchema.Options)!;

        Assert.Equal(45, segment.Angle);
        Assert.Null(segment.MeasuredAngle);
    }

    private static async Task AddSegmentAsync(DataDocumentFixture f, string name, int angle, double? measured)
    {
        await using var db = f.Harness.CreateContext();
        db.WallSegments.Add(new WallSegment { WallId = f.WallId, Name = name, Angle = angle, MeasuredAngle = measured });
        await db.SaveChangesAsync();
    }
}
