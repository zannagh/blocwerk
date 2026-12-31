// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using static Blocwerk.Core.Tests.WallProducts.WallProductQueueTests;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>An app admin's edit of a shared product is one write, on the version that was read.</summary>
public sealed class SharedProductEditTests
{
    private static readonly List<HoldPrice> Prices = [new(HoldPriceRegion.Eu, 89m, "EUR")];

    [Fact]
    public async Task ARefusedName_LeavesThePricesAsTheyWere()
    {
        using var s = await SceneAsync();
        await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Sloper");
        var edit = new SharedProductEdit
        {
            Name = FieldUpdate<string>.Set("Sloper"),
            Prices = FieldUpdate<IReadOnlyList<HoldPrice>?>.Set(Prices),
        };

        await Assert.ThrowsAsync<UserFacingException>(() => Admin(s).UpdateSharedAsync(s.ProductId, edit));

        Assert.Empty((await s.SeenOnAsync(s.H.WallId)).Prices);
    }

    [Fact]
    public async Task ASecondEditOfTheSameVersion_IsRefused_AndWritesNothing()
    {
        using var s = await SceneAsync();
        var read = SharedProductVersion.Of(await s.SeenOnAsync(s.H.WallId));
        await Admin(s).UpdateSharedAsync(s.ProductId, new SharedProductEdit
        {
            Read = read,
            BuyUrl = FieldUpdate<string?>.Set("https://first.example/"),
        });

        await Assert.ThrowsAsync<SharedProductChangedException>(() => Admin(s).UpdateSharedAsync(s.ProductId, new SharedProductEdit
        {
            Read = read,
            Name = FieldUpdate<string>.Set("Second"),
        }));

        var now = await s.SeenOnAsync(s.H.WallId);
        Assert.Equal(("Crimp", "https://first.example/"), (now.Name, now.BuyUrl));
    }

    [Fact]
    public async Task NameLinkAndPrices_AreWrittenTogether_AndTheNewVersionIsTaken()
    {
        using var s = await SceneAsync();
        await Admin(s).UpdateSharedAsync(s.ProductId, new SharedProductEdit
        {
            Read = SharedProductVersion.Of(await s.SeenOnAsync(s.H.WallId)),
            Name = FieldUpdate<string>.Set("Edge"),
            Prices = FieldUpdate<IReadOnlyList<HoldPrice>?>.Set(Prices),
        });

        var now = await s.SeenOnAsync(s.OtherWallId);
        Assert.Equal(("Edge", "https://shared.example/"), (now.Name, now.BuyUrl));
        Assert.Equal(Prices, now.Prices);
        await Admin(s).UpdateSharedAsync(s.ProductId, new SharedProductEdit { Read = SharedProductVersion.Of(now) });
    }

    private static async Task<WallProductScene> SceneAsync()
    {
        var s = await WallProductScene.CreateAsync();
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        return s;
    }
}
