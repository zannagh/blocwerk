// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A wall with two holds of an approved shared product (a set of A and B), and a second wall using it too.</summary>
internal sealed class WallProductScene : IDisposable
{
    public static readonly Guid A = Guid.NewGuid();
    public static readonly Guid B = Guid.NewGuid();

    public WallTestHarness H { get; } = new();

    public List<Hold> Holds { get; private set; } = [];

    public Guid ProductId { get; private set; }

    public Guid OtherWallId { get; private set; }

    public WallHoldProductService Walls(bool kiosk = false)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        context.KioskWallId.Returns(kiosk ? H.WallId : null);
        return new WallHoldProductService(H.DbContextFactory, H.CurrentUser, context, NullLogger<WallHoldProductService>.Instance);
    }

    public static async Task<WallProductScene> CreateAsync()
    {
        var s = new WallProductScene();
        s.Holds = await s.H.SeedWallAsync(holdCount: 2);
        s.ProductId = (await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Crimp")).Id;
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var product = await db.HoldProducts.SingleAsync();
        product.Approval = HoldApproval.Approved;
        product.BuyUrl = "https://shared.example/";
        product.SetMembers = [new HoldSetMember(A, "A"), new HoldSetMember(B, "B")];
        product.CreatedByUserId = null;
        var other = new Wall { Name = "Other", OwnerId = s.H.ActingUser.Id, Photo = [1], PhotoContentType = "image/jpeg" };
        db.Walls.Add(other);
        db.WallMembers.Add(new WallMember { WallId = other.Id, UserId = s.H.ActingUser.Id, Role = WallRole.Admin });
        s.OtherWallId = other.Id;
        var holds = await db.Holds.OrderBy(h => h.X).ToListAsync();
        foreach (var (hold, member) in holds.Zip([A, B]))
        {
            (hold.HoldProductId, hold.SetMemberId) = (s.ProductId, member);
        }

        await db.SaveChangesAsync();
        s.Holds = holds;
        return s;
    }

    /// <summary>A change by somebody who has just read the wall's version.</summary>
    public async Task<HoldProductView> ChangeAsync(Guid wallId, WallProductEdit edit, int confirmed = 0) =>
        await Walls().UpdateAsync(wallId, ProductId, edit, await VersionAsync(wallId), confirmed);

    public async Task<HoldProductView> ResetAsync(Guid wallId, int confirmed = 0) =>
        await Walls().ResetAsync(wallId, ProductId, await VersionAsync(wallId), confirmed);

    public async Task<WallProductVersion?> VersionAsync(Guid wallId)
    {
        await using var db = H.DbContextFactory.CreateDbContext();
        var own = await db.WallHoldProducts.AsNoTracking().FirstOrDefaultAsync(o => o.WallId == wallId && o.ProductId == ProductId);
        return own is null ? null : new WallProductVersion(own.Id, own.Version);
    }

    public async Task<HoldProductView> SeenOnAsync(Guid wallId) => (await Walls().GetAsync(wallId, ProductId))!;

    public async Task<Hold> HoldAsync(Guid id)
    {
        await using var db = H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        return await db.Holds.AsNoTracking().SingleAsync(h => h.Id == id);
    }

    public static WallProductEdit Link(string url) => new() { BuyUrl = FieldUpdate<string?>.Set(url) };

    public static WallProductEdit Set(params HoldSetMember[] members) =>
        new() { SetMembers = FieldUpdate<IReadOnlyList<HoldSetMember>?>.Set(members) };

    public static byte[] Picture(SKColor color)
    {
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();
    }

    public void Dispose() => H.Dispose();
}
