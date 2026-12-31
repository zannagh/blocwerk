// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Shared.HoldTools;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The hold products web UI's own state: a merge happens only after an explicit confirm, typed product details survive
/// the editor's re-renders, and the picker forgets what was open when another hold is selected.
/// </summary>
public sealed class HoldProductsWebStateTests
{
    [Fact]
    public void PickingATarget_NeverMerges_OnlyTheConfirmDoes()
    {
        var choice = new HoldMergeChoice();
        var target = Guid.NewGuid();

        choice.Pick(target.ToString());
        Assert.Null(choice.Confirm());

        choice.Pick(target.ToString());
        Assert.True(choice.Ask(12));
        Assert.Equal(12, choice.HoldCount);
        choice.Pick(Guid.NewGuid().ToString());
        Assert.False(choice.Confirming);

        choice.Pick(target.ToString());
        choice.Ask(3);
        Assert.Equal(target, choice.Confirm());
        Assert.Null(choice.Target);
        Assert.False(new HoldMergeChoice().Ask(1));
    }

    [Fact]
    public async Task TheMergePicker_OffersNoMergeUntilATargetIsPickedAndConfirmed()
    {
        var html = await OverlaySnapshotRenderer.RenderAsync<HoldMergePicker>(new()
        {
            [nameof(HoldMergePicker.FromName)] = "Euro Holds Ltd",
            [nameof(HoldMergePicker.Targets)] = new List<(Guid, string)> { (Guid.NewGuid(), "Euro Holds") },
            [nameof(HoldMergePicker.Preview)] = (Func<Guid, WallProductFields, Task<ProductMergePreview>>)(
                (_, _) => Task.FromResult(new ProductMergePreview([], 0, 0, 0, 0, []))),
        });

        Assert.Contains("Merge…</button>", html);
        Assert.Contains("disabled", html);
        Assert.DoesNotContain(">Merge</button>", html);
        Assert.Contains("<label", html);
    }

    [Fact]
    public async Task TheMergeConfirm_ShowsWhatDiffers_WhatGoes_AndHowManyHoldsOnHowManyWalls()
    {
        var difference = new ProductMergeDifference(WallProductFields.BuyUrl, "Buy link", "https://kept.example/", "https://goes.example/");

        var html = await OverlaySnapshotRenderer.RenderAsync<HoldMergeConfirmText>(new()
        {
            [nameof(HoldMergeConfirmText.FromName)] = "Jug",
            [nameof(HoldMergeConfirmText.IntoName)] = "Big Jug",
            [nameof(HoldMergeConfirmText.Preview)] = new ProductMergePreview([difference], 12, 3, 4, 2, ["A change of Jug is dropped."]),
        });

        Assert.Contains("12 holds on 3 walls will move", html);
        Assert.Contains("4 holds on 2 walls will lose the set name", html);
        Assert.Contains("keeps https://kept.example/. Tick to take https://goes.example/ instead.", html);
        Assert.Contains("A change of Jug is dropped.", html);
    }

    [Fact]
    public void TypedDetails_SurviveARerender_AndAnotherProductLoadsItsOwn()
    {
        var jug = new HoldProductView(Guid.NewGuid(), Guid.NewGuid(), "Euro Holds", "Jug", null, null);
        var draft = new HoldProductDraft();
        draft.Load(jug);

        draft.Name = "Jug X";
        draft.BuyUrl = "https://example.com/j";
        draft.Load(jug with { });

        Assert.Equal(("Jug X", "https://example.com/j"), (draft.Name, draft.BuyUrl));
        draft.Load(jug with { Id = Guid.NewGuid(), Name = "Crimp" });
        Assert.Equal(("Crimp", (string?)null), (draft.Name, draft.BuyUrl));
    }

    [Fact]
    public void AnAnswerThatArrivesAfterAnotherHoldWasSelected_IsDropped()
    {
        var session = new HoldProductPickerSession();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        session.Follow(a, null);
        var asked = session.Generation;

        session.Follow(a, Guid.NewGuid());
        Assert.True(session.IsCurrent(asked));

        session.Follow(b, null);
        Assert.False(session.IsCurrent(asked));
    }

    [Fact]
    public void SelectingAnotherHold_ClosesWhatWasOpen_AndReloads()
    {
        var session = new HoldProductPickerSession();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.True(session.Follow(a, null));
        (session.Editing, session.DetailsOpen, session.Error) = (true, true, "No.");

        Assert.False(session.Follow(a, null));
        Assert.True(session.Editing);

        Assert.True(session.Follow(b, null));
        Assert.Equal((false, false, (string?)null), (session.Editing, session.DetailsOpen, session.Error));

        var chosen = Guid.NewGuid();
        session.Chose(chosen);
        Assert.False(session.Follow(b, chosen));
    }
}
