// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Blocwerk.Web;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SkiaSharp;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The picture a floor of a gym's map is traced from.</summary>
public sealed class GymPlanPictureTests
{
    [Fact]
    public async Task ThePicture_IsStoredUpright_SmallerAndWithoutMetadata_AndIsNobodys()
    {
        using var h = new WallTestHarness();
        var (w, floor) = await FloorAsync(h);
        var log = new CapturingLogger<GymPlanPictureService>();
        var pictures = PicturesAs(h, w.Moderator, log: log);
        var (plan, lines) = (await GymMapKit.PlanAsync(h, w.GymId), await LogLinesAsync(h));

        await pictures.PutAsync(w.GymId, floor, TestImages.WithExifOrientation(TestImages.Noise(4000, 3000), 6));

        var stored = (await pictures.GetAsync(w.GymId, floor))!;
        using var codec = SKCodec.Create(new SKMemoryStream(stored));
        Assert.Equal((1800, 2400, SKEncodedOrigin.TopLeft), (codec.Info.Width, codec.Info.Height, codec.EncodedOrigin));
        Assert.DoesNotContain("Exif", System.Text.Encoding.Latin1.GetString(stored), StringComparison.Ordinal);
        await pictures.PutAsync(w.GymId, floor, TestImages.Noise(30, 20));
        await pictures.RemoveAsync(w.GymId, floor);
        Assert.Null(await pictures.GetAsync(w.GymId, floor));

        // Nothing but the picture's own row says anything happened, and nothing says who.
        var after = await GymMapKit.PlanAsync(h, w.GymId);
        Assert.Equal((plan.Revision, plan.DraftById, plan.DraftAt), (after.Revision, after.DraftById, after.DraftAt));
        Assert.Equal(lines, await LogLinesAsync(h));
        Assert.Equal(3, log.Lines.Count);
        Assert.DoesNotContain(log.Lines, e => e.Message.Contains(w.Moderator.Id.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OnAMapNobodyHasDrawn_AnEmptyDraftBegins_ThatNamesNobody()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var shown = (await GymMapKit.MapsAs(h, w.Owner).DraftAsync(w.GymId)).Document.Floors[0].Id;

        await PicturesAs(h, w.Owner).PutAsync(w.GymId, shown, TestImages.Noise(30, 20));

        Assert.NotNull(await PicturesAs(h, w.Moderator).GetAsync(w.GymId, shown));
        var plan = await GymMapKit.PlanAsync(h, w.GymId);
        Assert.Equal((1, null, null), (plan.Revision, plan.DraftById, plan.DraftAt));
        var draft = await GymMapKit.MapsAs(h, w.Moderator).DraftAsync(w.GymId);
        Assert.Equal((shown, null), (Assert.Single(draft.Document.Floors).Id, draft.ChangedBy));
    }

    [Theory]
    [InlineData("climber")]
    [InlineData("signed out")]
    [InlineData("kiosk")]
    [InlineData("rules not accepted")]
    public async Task OnlyTheGymsPeople_PutSeeOrRemoveIt(string who)
    {
        using var h = new WallTestHarness();
        var (w, floor) = await FloorAsync(h);
        await PicturesAs(h, w.Owner).PutAsync(w.GymId, floor, TestImages.Noise(30, 20));
        var user = who switch
        {
            "climber" => await GymKit.AccountAsync(h, "climber"),
            "signed out" => null,
            _ => w.Moderator,
        };
        if (who == "rules not accepted")
        {
            user!.TermsAcceptedAt = null;
        }

        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(who == "kiosk");
        var pictures = PicturesAs(h, user, kiosk);

        await Assert.ThrowsAnyAsync<Exception>(() => pictures.PutAsync(w.GymId, floor, TestImages.Noise(40, 20)));
        await Assert.ThrowsAnyAsync<Exception>(() => pictures.GetAsync(w.GymId, floor));
        await Assert.ThrowsAnyAsync<Exception>(() => pictures.RemoveAsync(w.GymId, floor));
        Assert.IsType<NotFound>(await GymPlanPictureEndpoints.GetAsync(w.GymId, floor, new DefaultHttpContext(), pictures, default));
        Assert.NotNull(await PicturesAs(h, w.Owner).GetAsync(w.GymId, floor));
    }

    [Fact]
    public async Task TheGymsPeople_GetItFromItsRoute_NotStored_AndNoOtherGymsPeople()
    {
        using var h = new WallTestHarness();
        var (w, floor) = await FloorAsync(h);
        var (otherId, other) = await GymKit.GymAsync(h, "Another gym");
        await PicturesAs(h, w.Owner).PutAsync(w.GymId, floor, TestImages.Noise(30, 20));
        var http = new DefaultHttpContext();

        var mine = await GymPlanPictureEndpoints.GetAsync(w.GymId, floor, http, PicturesAs(h, w.Moderator), default);

        Assert.Equal("image/jpeg", Assert.IsType<FileContentHttpResult>(mine).ContentType);
        Assert.Equal("private, no-store", http.Response.Headers.CacheControl.ToString());
        Assert.IsType<NotFound>(await GymPlanPictureEndpoints.GetAsync(w.GymId, floor, http, PicturesAs(h, other), default));
        Assert.IsType<NotFound>(await GymPlanPictureEndpoints.GetAsync(otherId, floor, http, PicturesAs(h, other), default));
    }

    [Fact]
    public async Task TheRoute_AsksForASignIn_AndRefusesApiKeys()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<IGymPlanPictureService>());
        await using var app = builder.Build();
        app.MapGymPlanPictures();

        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints));

        Assert.NotNull(endpoint.Metadata.GetMetadata<IAuthorizeData>());
        Assert.NotNull(endpoint.Metadata.GetMetadata<DeniesApiKeyPrincipals>());
    }

    [Theory]
    [InlineData("no picture", GymPlanPictureImage.UnreadableMessage)]
    [InlineData("too large", GymPlanPictureService.TooLargeMessage)]
    [InlineData("no floor", GymPlanPictureService.NoFloorMessage)]
    public async Task AnUploadThatIsNotTaken_SaysWhy(string what, string message)
    {
        using var h = new WallTestHarness();
        var (w, floor) = await FloorAsync(h);
        var upload = what switch
        {
            "no picture" => "not a picture"u8.ToArray(),
            "too large" => new byte[GymPlanPictureService.MaxBytes + 1],
            _ => TestImages.Noise(30, 20),
        };

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => PicturesAs(h, w.Owner).PutAsync(w.GymId, what == "no floor" ? Guid.NewGuid() : floor, upload));

        Assert.Equal(message, refused.Message);
    }

    [Fact]
    public async Task Publishing_RemovesThePicturesOfFloorsThatAreGone()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (kept, gone) = (GymMapKit.Floor(), GymMapKit.Floor() with { Name = "Upstairs" });
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, new([kept, gone]));
        var pictures = PicturesAs(h, w.Owner);
        await pictures.PutAsync(w.GymId, kept.Id, TestImages.Noise(30, 20));
        await pictures.PutAsync(w.GymId, gone.Id, TestImages.Noise(30, 20));

        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, new([kept]));

        Assert.NotNull(await pictures.GetAsync(w.GymId, kept.Id));
        Assert.Null(await pictures.GetAsync(w.GymId, gone.Id));
    }

    private static GymPlanPictureService PicturesAs(
        WallTestHarness h, User? who, IKioskContext? kiosk = null, CapturingLogger<GymPlanPictureService>? log = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        if (who is null)
        {
            current.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));
        }
        else
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        return new GymPlanPictureService(h.DbContextFactory, current, log ?? new CapturingLogger<GymPlanPictureService>(), kiosk);
    }

    // A gym whose saved draft has one floor.
    private static async Task<(SectionWorld World, Guid Floor)> FloorAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var map = GymMapKit.Map();
        await GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(w.GymId, map, 0);
        return (w, map.Floors[0].Id);
    }

    private static async Task<int> LogLinesAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.GymLog.CountAsync();
    }
}
