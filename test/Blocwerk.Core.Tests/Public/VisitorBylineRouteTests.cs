// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Enums;
using static Blocwerk.Core.Tests.Public.PublicReadKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Who an app without an account reads as a boulder's setter: it shows the document's own byline, read from the wall's
/// index and boulders document, through authentication and the app's own authorization.
/// </summary>
public sealed class VisitorBylineRouteTests
{
    [Theory]
    [InlineData(new[] { ShownAs.MadeUp }, false)]
    [InlineData(new[] { ShownAs.Nothing }, false)]
    [InlineData(new[] { ShownAs.Name, ShownAs.Nothing }, false)]
    [InlineData(new[] { ShownAs.Name }, true)]
    public async Task OnlyWhoSharesTheirName_IsNamed_AsRecordedSetterAndAsTheOneWhoAddedIt(ShownAs[] answers, bool named)
    {
        using var f = await DocumentsAsync(isPublic: true);
        foreach (var answer in answers)
        {
            await MeProfileControllerTests.RealCurrentUser(f.Harness, f.Setter).SetShownOnPublicWallsAsync(answer);
        }

        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);
        var text = await BouldersAsync(server, f.WallId);
        var bylines = JsonSerializer.Deserialize<BouldersDocument>(text, DataDocumentSchema.Options)!.Boulders.ToDictionary(b => b.Id, b => b.SetBy);

        // The published boulder has them as its recorded setter, the historic one only as who added it.
        Assert.Equal(2, bylines.Count);
        Assert.Equal(named ? f.Setter.DisplayName : "a setter", bylines[f.PublishedId]);
        Assert.Equal(named ? f.Setter.DisplayName : "a setter", bylines[f.HistoricId]);
        Assert.Equal(named, text.Contains(f.Setter.DisplayName, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(f.Setter.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> BouldersAsync(PublicReadPipeline server, Guid wallId)
    {
        var index = JsonSerializer.Deserialize<DataDocumentIndex>(
            await server.Client.GetStringAsync($"/api/walls/{wallId}/docs"), DataDocumentSchema.Options)!;
        var sha = DataDocumentFixture.Sha(index, DataDocumentKinds.Boulders);
        return await server.Client.GetStringAsync($"/api/walls/{wallId}/d/{DataDocumentKinds.Boulders}/{sha}");
    }
}
