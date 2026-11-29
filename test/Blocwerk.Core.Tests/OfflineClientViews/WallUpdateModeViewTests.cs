// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Client.Pages;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Tests.OfflineClientStore;
using static Blocwerk.Core.Tests.OfflineClientStore.StoreWorld;
using static Blocwerk.Core.Tests.OfflineClientViews.ViewWorld;

namespace Blocwerk.Core.Tests.OfflineClientViews;

/// <summary>
/// Update mode offline, as on the Server: the wall, its boulders and its 3D view show "being updated" to everyone but
/// the admin who turned it on (their id from the wall document, the viewer's own from their mine document).
/// </summary>
public sealed class WallUpdateModeViewTests
{
    private const string Notice = "This wall is currently being updated";
    private static readonly Guid Enabler = Guid.Parse("e1111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("e2222222-2222-2222-2222-222222222222");

    public static TheoryData<string, Guid?, bool> Viewers => new()
    {
        { UserA, Enabler, false }, // the admin who turned it on
        { UserA, Other, true }, // another member or admin
        { UserA, null, true }, // a mine row stored before it carried the id
        { Anon, null, true }, // a share link
    };

    [Theory]
    [MemberData(nameof(Viewers))]
    public async Task TheWall_IsHidden_FromAllButTheEnablingAdmin(string partition, Guid? viewer, bool hidden)
    {
        await using var view = await ViewHarness.StartAsync(Updating(partition, viewer), Path(partition, $"walls/{Wall}") + "?style=all");
        var html = await view.RenderAsync<WallViewPage>(new() { ["WallId"] = Wall, ["ShareToken"] = partition == Anon ? "tok" : null });

        Assert.Equal(hidden, html.Contains(Notice, StringComparison.Ordinal));
        Assert.Equal(!hidden, html.Contains("Crimp Line", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Viewers))]
    public async Task ABoulder_IsHidden_FromAllButTheEnablingAdmin(string partition, Guid? viewer, bool hidden)
    {
        await using var view = await ViewHarness.StartAsync(Updating(partition, viewer), Path(partition, $"walls/{Wall}/boulders/{Crimp}"));
        var html = await view.RenderAsync<BoulderPage>(new()
        {
            ["WallId"] = Wall,
            ["BoulderId"] = Crimp,
            ["ShareToken"] = partition == Anon ? "tok" : null,
        });

        Assert.Equal(hidden, html.Contains(Notice, StringComparison.Ordinal));
        Assert.Equal(!hidden, html.Contains("<h1 title=\"Crimp Line\">", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The3DView_IsHidden_FromAnotherMember()
    {
        await using var view = await ViewHarness.StartAsync(Updating(UserA, Other), $"walls/{Wall}/3d");
        var html = await view.RenderAsync<Wall3DPage>(new() { ["WallId"] = Wall });

        Assert.Contains(Notice, html, StringComparison.Ordinal);
        Assert.DoesNotContain("wall3d-page", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWallOutOfUpdateMode_ShowsAsBefore()
    {
        await using var view = await ViewHarness.StartAsync(CachedDevice(UserA), $"walls/{Wall}?style=all");
        var html = await view.RenderAsync<WallViewPage>(new() { ["WallId"] = Wall });

        Assert.DoesNotContain(Notice, html, StringComparison.Ordinal);
        Assert.Contains("Crimp Line", html, StringComparison.Ordinal);
    }

    private static string Path(string partition, string path) => partition == Anon ? $"{path}/shared/tok" : path;

    // The cached wall in update mode (turned on by Enabler), the viewer's mine row naming them as viewer.
    private static FakeStoreSource Updating(string partition, Guid? viewer)
    {
        var source = CachedDevice(partition);
        var docs = source.Docs[(partition, Wall)].Docs.ToDictionary(d => d.Key, d => d.Value);
        docs[DataDocumentKinds.Wall] = new(Sha('u'), Json(WallDoc() with { UnderMaintenance = true, MaintenanceByUserId = Enabler }));
        Put(
            source,
            partition,
            docs,
            shareWall: partition == Anon ? Wall : null,
            mine: partition == Anon ? null : [Marks() with { ViewerId = viewer }]);
        return source;
    }
}
