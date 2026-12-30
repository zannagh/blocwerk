// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.Scan;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>A suggested direction is only for who may edit the wall's holds; for everybody else the field is not there at all.</summary>
public sealed class WhoSeesSuggestionsTests
{
    private static readonly ShapePoint Down = new() { Dx = 0, Dy = 0.05 };

    [Theory]
    [InlineData("owner", true)]
    [InlineData("admin", true)]
    [InlineData("moderator", true)]
    [InlineData("member", false)]
    [InlineData("guest", false)]
    [InlineData("share link", false)]
    [InlineData("kiosk", false)]
    [InlineData("kiosk of the owner", false)]
    [InlineData("visitor", false)]
    public async Task TheHoldsDocument_CarriesIt_ForHoldEditorsOnly(string viewer, bool sees)
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            Assert.True((await db.Holds.FirstAsync(x => x.WallId == f.WallId)).ProposePull(Down, 7));
            (await db.Walls.FirstAsync(x => x.Id == f.WallId)).IsPublic = viewer == "visitor";
            await db.SaveChangesAsync();
        }

        if (viewer.StartsWith("kiosk", StringComparison.Ordinal))
        {
            f.BindKiosk(f.WallId);
        }

        f.Caller = viewer switch
        {
            "owner" or "kiosk of the owner" => f.Harness.Owner,
            "admin" => await f.Harness.AddMemberAsync("admin@test", WallRole.Admin),
            "moderator" => f.Setter,
            "member" => f.Member,
            "guest" => await f.Harness.AddMemberAsync("guest@test", WallRole.Guest),
            _ => null,
        };
        var token = viewer == "share link" ? DataDocumentFixture.ShareToken : null;

        var audience = (await f.AccessAsync(token)).Audience!.Value;
        var sha = DataDocumentFixture.Sha(await f.IndexAsync(token), DataDocumentKinds.Holds);
        var json = Encoding.UTF8.GetString((await f.Service().GetAsync(f.WallId, audience, DataDocumentKinds.Holds, sha, default))!.Json);

        Assert.Contains("\"radius\"", json);
        Assert.Equal(sees, json.Contains("proposedPull", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(WallRole.Admin, false, true)]
    [InlineData(WallRole.Moderator, false, true)]
    [InlineData(WallRole.Member, false, false)]
    [InlineData(WallRole.Admin, true, false)]
    [InlineData(WallRole.Moderator, true, false)]
    public async Task AWatchedSearch_TellsHoldEditorsOnly(WallRole role, bool onKiosk, bool sees)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("viewer@test", role);
        var previews = new RecognitionPreviews();
        using var run = previews.Begin(h.WallId);
        run.Detected([new DetectedHold(0.3, 0.3, 0.05, null, 0.9, 0.1, 0.08)], HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.05, HoldColorTestPhoto.Red)));
        run.Directing(1);
        run.Directed([(0, Down, 7)]);
        using var searches = new HoldSearchJobs();

        var answer = Assert.IsType<OkObjectResult>(await Controller(h, searches, previews, onKiosk).Recognition(h.WallId));

        var seen = Assert.IsType<DeviceRecognitionPreview>(answer.Value);
        Assert.Single(seen.Holds);
        Assert.Equal(sees ? ("Directing", 1, 1, true) : ("Done", 0, 0, false), (seen.Stage, seen.DirectionCount, seen.DirectedCount, seen.DirectionsPending));
        Assert.Equal(sees, JsonSerializer.Serialize(seen, JsonSerializerOptions.Web).Contains("proposedPull", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AtTheEnd_TheAppHears_WhetherMoreDirectionsMayCome(bool moreMayCome)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("viewer@test", WallRole.Admin);
        var previews = new RecognitionPreviews();
        using var run = previews.Begin(h.WallId);
        using var searches = new HoldSearchJobs();
        async Task<(string Stage, int Wanted, int Answered, bool Pending)> Read()
        {
            var answer = Assert.IsType<OkObjectResult>(await Controller(h, searches, previews, onKiosk: false).Recognition(h.WallId));
            var seen = Assert.IsType<DeviceRecognitionPreview>(answer.Value);
            return (seen.Stage, seen.DirectionCount, seen.DirectedCount, seen.DirectionsPending);
        }

        run.Saving();
        Assert.Equal(("Saving", 0, 0, false), await Read());
        run.Directing(2);
        Assert.Equal(("Directing", 2, 0, true), await Read());
        if (moreMayCome)
        {
            run.LetGo();
        }

        run.Done();
        Assert.Equal(("Done", 2, 0, moreMayCome), await Read());
    }

    [Fact]
    public async Task AViewThatEndsWhileTheModelStillLoads_PromisesNoDirections()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("viewer@test", WallRole.Admin);
        var previews = new RecognitionPreviews();
        using var run = previews.Begin(h.WallId);
        using var searches = new HoldSearchJobs();
        run.Saving();
        run.LetGo();

        var answer = Assert.IsType<OkObjectResult>(await Controller(h, searches, previews, onKiosk: false).Recognition(h.WallId));

        var seen = Assert.IsType<DeviceRecognitionPreview>(answer.Value);
        Assert.Equal(("Done", 0, false), (seen.Stage, seen.DirectionCount, seen.DirectionsPending));
    }

    private static DeviceWallStandingController Controller(WallTestHarness h, HoldSearchJobs searches, RecognitionPreviews previews, bool onKiosk)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(onKiosk);
        kiosk.KioskWallId.Returns(onKiosk ? h.WallId : null);
        return new(
            h.DbContextFactory, h.CurrentUser, Substitute.For<IWallService>(), new ScanProgressScenario(h).Service(kiosk), searches, kiosk, previews)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }
}
