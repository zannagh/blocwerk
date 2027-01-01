// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services.Inventory;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Inventory;
using Microsoft.AspNetCore.Components;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>The hold inventory says how a product is mounted, which of its set are missing, and what it costs.</summary>
public sealed class HoldInventoryProductDetailTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    [Fact]
    public async Task ASet_ShowsItsMounts_WhatIsMissing_AndTheFirstRegionsPrice()
    {
        var html = await RenderAsync(mayEdit: false);

        Assert.Contains("Screws or bolt", html);
        Assert.Contains("1 of 2 on this wall", html);
        Assert.Contains("Missing: 2/2", html);
        Assert.Contains("89 &#x20AC;", html);
        Assert.DoesNotContain("CHF 95", html);
        Assert.DoesNotContain(">Edit</button>", html);
    }

    [Fact]
    public async Task WithNoHoldSaidToBeWhichOne_NothingIsCalledMissing()
    {
        var html = await RenderAsync(mayEdit: false, members: [null, null]);

        Assert.Contains("Set of 2, not recorded which ones", html);
        Assert.DoesNotContain("on this wall", html);
        Assert.DoesNotContain("Missing:", html);
    }

    [Fact]
    public async Task WithOnlySomeHoldsSaid_TheOthersAreNotCalledMissing()
    {
        var html = await RenderAsync(mayEdit: false, members: [First, null]);

        Assert.Contains("1 of 2 recorded", html);
        Assert.DoesNotContain("on this wall", html);
        Assert.DoesNotContain("Missing:", html);
    }

    [Fact]
    public async Task OnlySomeoneWhoMayEdit_GetsEdit()
    {
        Assert.Contains(">Edit</button>", await RenderAsync(mayEdit: true));
    }

    [Fact]
    public async Task AKiosk_GetsNoEdit_EvenWithAnEditorSignedIn()
    {
        using var s = await WallProductScene.CreateAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(s.H.WallId);

        var read = await new WallHoldInventoryReader(s.H.DbContextFactory, s.H.CurrentUser, kiosk).ReadAsync(s.H.WallId, null);

        Assert.Equal(WallHoldInventoryStatus.Shown, read.Status);
        Assert.False(read.CanEditHolds);
    }

    private static Task<string> RenderAsync(bool mayEdit, Guid?[]? members = null)
    {
        var product = new HoldsDocumentProduct(
            Guid.NewGuid(),
            "Euro Holds",
            "Crimp",
            null,
            null,
            ["Screw", "Bolt"],
            [new HoldsDocumentSetHold(First, "1/2"), new HoldsDocumentSetHold(Second, "2/2")],
            [new HoldsDocumentPrice("Eu", 89m, "EUR"), new HoldsDocumentPrice("Switzerland", 95m, "CHF")]);
        HoldsDocumentHold[] holds = [.. (members ?? [First]).Select(member => new HoldsDocumentHold(
            Guid.NewGuid(), null, 1, 0.5, 0.5, 0.02, null, "Jug", null, false, false, false, null, null, null, null,
            Product: product.Id, SetMember: member))];
        Dictionary<string, object?> parameters = new()
        {
            [nameof(HoldInventoryList.Holds)] = new HoldsDocument(1, Guid.NewGuid(), 1, holds, [product]),
        };
        if (mayEdit)
        {
            parameters[nameof(HoldInventoryList.OnEdit)] = EventCallback.Factory.Create<Guid>(new object(), _ => { });
        }

        return OverlaySnapshotRenderer.RenderAsync<HoldInventoryList>(parameters);
    }
}
