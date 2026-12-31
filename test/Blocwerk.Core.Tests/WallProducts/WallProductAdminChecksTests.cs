// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using System.Text.RegularExpressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>What an app admin confirms is what happens, a merge keeps a waiting proposal true, and the queue stays small.</summary>
public sealed partial class WallProductAdminChecksTests
{
    [Fact]
    public async Task AWaitingProposal_DoesNotUndoWhatTheMergeTook()
    {
        using var s = await WallProductScene.CreateAsync();
        var (from, _) = await WallProductMergeTests.OtherProductAsync(s, "A", "B");
        await ChangeAsync(s, from, p => p.BuyUrl = "https://from.example/");
        await ChangeAsync(s, s.ProductId, p =>
        {
            p.OpenProposal();
            p.ProposedName = "Better crimp";
        });

        await WallProductQueueTests.Admin(s).MergeProductsAsync(from, s.ProductId, WallProductFields.BuyUrl);

        await using var db = s.H.DbContextFactory.CreateDbContext();
        var product = await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId);
        Assert.Equal(("Better crimp", "https://from.example/"), (product.ProposedName, product.ProposedBuyUrl));
    }

    [Fact]
    public async Task AMergeThatIsNotWhatWasShown_IsRefused()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, _) = await WallProductMergeTests.OtherProductAsync(s, "A", "B");
        var admin = WallProductQueueTests.Admin(s);
        var shown = await admin.PreviewProductMergeAsync(s.ProductId, into);
        await ChangeAsync(s, into, p => p.BuyUrl = "https://since.example/");

        await Assert.ThrowsAsync<HoldMergeChangedException>(() => admin.MergeProductsAsync(s.ProductId, into, seen: shown.Seen));

        Assert.Equal(s.ProductId, (await s.HoldAsync(s.Holds[0].Id)).HoldProductId);
        var again = await admin.PreviewProductMergeAsync(s.ProductId, into);
        Assert.Equal(2, await admin.MergeProductsAsync(s.ProductId, into, seen: again.Seen));
    }

    [Fact]
    public async Task TheQueueList_StopsAtAHundred()
    {
        using var s = await WallProductScene.CreateAsync();
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            for (var i = 0; i < 101; i++)
            {
                var wall = new Wall { Name = $"Wall {i}", OwnerId = s.H.ActingUser.Id, Photo = [1], PhotoContentType = "image/jpeg" };
                db.Add(wall);
                db.Add(new WallHoldProduct
                {
                    WallId = wall.Id, ProductId = s.ProductId, Changed = WallProductFields.Name, Name = $"Ours {i}", InQueue = true,
                });
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(100, (await WallProductQueueTests.Admin(s).WallChangesAsync()).Count);
    }

    [Fact]
    public async Task TheQueueList_ReadsNoPictures()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, new WallProductEdit { Image = Services.FieldUpdate<byte[]?>.Set(WallProductScene.Picture(SKColors.Red)) });
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        var commands = new Commands();
        ((TestDbContextFactory)s.H.DbContextFactory).Interceptors = [commands];

        await WallProductQueueTests.Admin(s).WallChangesAsync();

        Assert.NotEmpty(commands.Texts);
        Assert.DoesNotContain(commands.Texts, text => Picture().IsMatch(text));
    }

    // The picture's own column, not its hash or its type.
    [GeneratedRegex("\\.\"(Proposed)?Image\"(,|\\s+FROM)")]
    private static partial Regex Picture();

    private static async Task ChangeAsync(WallProductScene s, Guid productId, Action<HoldProduct> change)
    {
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        change(await db.HoldProducts.SingleAsync(p => p.Id == productId));
        await db.SaveChangesAsync();
    }

    private sealed class Commands : DbCommandInterceptor
    {
        public List<string> Texts { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
