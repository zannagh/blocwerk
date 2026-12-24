// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The two rules on the files a wall hands out by hash, side by side for every kind of caller: which 3D model's files, and
/// which clips' previews.
/// </summary>
public sealed class AssetRuleByCallerTests : IDisposable
{
    private const string Photo = "photo";
    private const string Shown = "shown model";
    private const string Replaced = "replaced model";
    private const string Clean = "clean clip";
    private const string Unconverted = "clean clip, not converted";
    private const string Old = "old clip";
    private const string Refused = "clip that cannot be cleaned";

    private readonly AssetRouteFixture f = new();

    public void Dispose() => f.Dispose();

    [Theory]
    [InlineData("stranger", false)]
    [InlineData("stranger", true, Photo)] // The 3D view's files stay closed on a public wall.
    [InlineData("share link", false, Photo, Shown, Clean)]
    [InlineData("share link", true, Photo, Shown, Clean)]
    [InlineData("visitor link", false, Photo, Shown)]
    [InlineData("tablet", false, Photo, Shown)]
    [InlineData("tablet", true, Photo, Shown)]
    [InlineData("member picked on the tablet", false, Photo, Shown, Replaced, Clean, Unconverted)]
    [InlineData("uploader picked on the tablet", false, Photo, Shown, Replaced, Clean, Unconverted)]
    [InlineData("member", false, Photo, Shown, Replaced, Clean, Unconverted, Old)]
    [InlineData("member", true, Photo, Shown, Replaced, Clean, Unconverted, Old)]
    [InlineData("uploader", false, Photo, Shown, Replaced, Clean, Unconverted, Old)] // The refused one they get by its id.
    public async Task EachCaller_GetsTheseFilesAndNoOther(string who, bool publicWall, params string[] expected)
    {
        var files = await SeedAsync(publicWall);
        await ActAsAsync(who);

        var served = new List<string>();
        foreach (var (name, sha) in files)
        {
            if (await f.Resolver().ResolveAsync(f.Harness.WallId, sha, who == "share link" ? AssetRouteFixture.ShareToken : null, default) is not null)
            {
                served.Add(name);
            }
        }

        Assert.Equal(expected, served);
    }

    private async Task ActAsAsync(string who)
    {
        if (who.Contains("tablet"))
        {
            f.BindKiosk(f.Harness.WallId);
        }

        if (who == "visitor link")
        {
            f.Kiosk.VisitorWallId.Returns(f.Harness.WallId);
            f.Kiosk.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddHours(1));
        }

        f.Caller = who.Split(' ')[0] switch
        {
            "uploader" => f.Harness.Owner,
            "member" => await ScanViewSeed.AddMemberAsync(f, WallRole.Member),
            _ => null,
        };
    }

    private async Task<List<(string Name, string Sha)>> SeedAsync(bool publicWall)
    {
        var seeded = await f.SeedAsync();
        byte[] replaced = [30, 1], unconverted = [30, 2], old = [30, 3], refused = [30, 4];
        var stored = await f.CaptureFiles.SaveAsync(replaced, ".jpg", default);
        await ScanViewSeed.ChangeAsync(f, async db =>
        {
            (await db.Walls.FindAsync(f.Harness.WallId))!.IsPublic = publicWall;
            var model = new WallGeometryModel { WallId = f.Harness.WallId, Json = "{}", Source = "test", IsActive = false };
            db.WallGeometryModels.Add(model);
            db.WallGeometryTextures.Add(new WallGeometryTexture
            {
                GeometryModelId = model.Id, FacetId = "F1", StoredPath = stored, SizeBytes = replaced.Length, Sha256 = ContentHash.Of(replaced),
            });
            var boulder = new Boulder { WallId = f.Harness.WallId, Name = "Clips", CreatedByUserId = f.Harness.Owner.Id };
            db.Boulders.Add(boulder);
            db.BetaVideos.Add(Clip(boulder, unconverted, BetaVideoEncodingStatus.Failed, clean: true, membersKeep: false));
            db.BetaVideos.Add(Clip(boulder, old, BetaVideoEncodingStatus.Ready, clean: false, membersKeep: true));
            db.BetaVideos.Add(Clip(boulder, refused, BetaVideoEncodingStatus.Ready, clean: false, membersKeep: false));
        });
        return
        [
            (Photo, seeded.Panel), (Shown, seeded.Texture), (Replaced, AssetRouteFixture.Hex(replaced)), (Clean, seeded.VideoThumbnail),
            (Unconverted, AssetRouteFixture.Hex(unconverted)), (Old, AssetRouteFixture.Hex(old)), (Refused, AssetRouteFixture.Hex(refused)),
        ];
    }

    private BetaVideo Clip(Boulder boulder, byte[] preview, BetaVideoEncodingStatus status, bool clean, bool membersKeep) => new()
    {
        BoulderId = boulder.Id, UploadedByUserId = f.Harness.Owner.Id, ContentType = "video/mp4", Thumbnail = preview, EncodingStatus = status,
        MetadataRemovedAt = clean ? DateTimeOffset.UtcNow : null, MembersKeepUncleaned = membersKeep,
    };
}
