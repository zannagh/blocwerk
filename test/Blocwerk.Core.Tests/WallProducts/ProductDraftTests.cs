// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldProducts;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>The product form sends only what was changed, and a renamed hold of a set stays the same hold.</summary>
public sealed class ProductDraftTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void AnUntouchedForm_SendsNothing()
    {
        var edit = ProductDraft.From(View("1/2", "2/2")).ToWallEdit();

        Assert.False(edit.Name.HasValue || edit.BuyUrl.HasValue || edit.Image.HasValue
            || edit.Mounts.HasValue || edit.SetMembers.HasValue || edit.Prices.HasValue);
    }

    [Fact]
    public void GeneratedNames_KeepTheIdOfTheirPlace_WhenTheCountOrTheStyleChanges()
    {
        var draft = ProductDraft.From(View("1/3", "2/3", "3/3"));

        (draft.Count, draft.Naming) = (2, SetNaming.Letters);
        var sent = draft.ToWallEdit().SetMembers.Value!;

        Assert.Equal([(A, "Hold A"), (B, "Hold B")], sent.Select(m => (m.Id, m.Name)));
    }

    [Theory]
    [InlineData("Jug\nLong\nPinch", new[] { "A", "B", "C" })]   // one renamed
    [InlineData("Pinch\nJug", new[] { "C", "A" })]              // one removed, reordered
    [InlineData("Jug\nPinch\nNew", new[] { "A", "C", "B" })]    // as many in as out: a rename
    [InlineData("Jug\nCrimp\nPinch\nNew", new[] { "A", "B", "C", "-" })]
    public void OwnNames_KeepTheIdOfTheName(string typed, string[] ids)
    {
        var draft = ProductDraft.From(View("Jug", "Crimp", "Pinch"));

        draft.OwnNames = typed;
        var sent = ProductSetNames.Members(draft.Loaded.SetMembers, SetNaming.Own, draft.SetNames);

        var byLetter = new Dictionary<Guid, string> { [A] = "A", [B] = "B", [C] = "C", [Guid.Empty] = "-" };
        Assert.Equal(ids, sent.Select(m => byLetter[m.Id]));
    }

    [Fact]
    public void Prices_AcceptAComma_FollowTheRegionsCurrency_AndRefuseWords()
    {
        var draft = ProductDraft.From(View());
        draft.AddPrice();
        draft.Prices[0].Region = HoldPriceRegion.Switzerland;
        draft.Prices[0].Amount = "92,50";

        Assert.Equal(new HoldPrice(HoldPriceRegion.Switzerland, 92.50m, "CHF"), Assert.Single(draft.ToWallEdit().Prices.Value!));

        draft.Prices[0].Amount = "about 90";
        Assert.Throws<UserFacingException>(() => draft.ToWallEdit());
    }

    [Theory]
    [InlineData("1.299")]
    [InlineData("1,299")]
    public void APriceWithMoreThanTwoDecimals_IsRefused_NotRounded(string typed)
    {
        var draft = ProductDraft.From(View());
        draft.AddPrice();
        draft.Prices[0].Amount = typed;

        Assert.Contains("two decimals", Assert.Throws<UserFacingException>(() => draft.ToWallEdit()).Message);
    }

    [Theory]
    [InlineData("1,200")]
    [InlineData("1.500")]
    [InlineData("2,990")]
    [InlineData("1.200")]
    public void AThousandWithASeparator_IsRefused_AndAsksWhatWasMeant(string typed)
    {
        var draft = ProductDraft.From(View());
        draft.AddPrice();
        draft.Prices[0].Amount = typed;

        Assert.Contains("did you mean", Assert.Throws<UserFacingException>(() => draft.ToWallEdit()).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("1,2", "1.2")]
    [InlineData("1200", "1200")]
    [InlineData("1 200", "1200")]
    public void AnAmountThatMeansOneThing_IsTaken(string typed, string meant)
    {
        var draft = ProductDraft.From(View());
        draft.AddPrice();
        draft.Prices[0].Amount = typed;

        Assert.Equal(decimal.Parse(meant, System.Globalization.CultureInfo.InvariantCulture), Assert.Single(draft.ToWallEdit().Prices.Value!).Amount);
    }

    [Theory]
    [InlineData("Jug,Crimp")]
    [InlineData("")]
    public void ASetWithItsNamesEmptied_IsRefused_NotRemoved(string had)
    {
        var draft = ProductDraft.From(View(had.Split(',', StringSplitOptions.RemoveEmptyEntries)));
        (draft.IsSet, draft.Naming, draft.OwnNames) = (true, SetNaming.Own, "  ");

        Assert.Contains("untick", Assert.Throws<UserFacingException>(() => draft.ToWallEdit()).Message);
    }

    [Fact]
    public void AnEmptiedAmount_IsRefused_TheRowsButtonDeletes()
    {
        var draft = ProductDraft.From(View());
        draft.AddPrice();

        Assert.Contains("remove that row", Assert.Throws<UserFacingException>(() => draft.ToWallEdit()).Message);
    }

    [Fact]
    public void WhatWasTyped_StaysOnTopOfSomebodyElsesChange()
    {
        var read = View("1/2", "2/2");
        var draft = ProductDraft.From(read);
        draft.Name = "Mine";

        var now = read with { Name = "Theirs", BuyUrl = "https://theirs.example/" };
        var onto = draft.Onto(now).ToSharedEdit();

        Assert.Equal("Mine", onto.Name.Value);
        Assert.False(onto.BuyUrl.HasValue);
        Assert.Equal(SharedProductVersion.Of(now), onto.Read);
        Assert.Equal(2, draft.ChangedSince(now).Count);
    }

    [Fact]
    public void FortyHoldsWithLetters_AreRefused_NotCutToTwentySix()
    {
        var draft = ProductDraft.From(View());
        (draft.IsSet, draft.Naming, draft.Count) = (true, SetNaming.Letters, 40);

        Assert.Throws<UserFacingException>(() => draft.ToWallEdit());
    }

    [Fact]
    public void ASetOfOne_StaysOne_WhenNothingIsTouched()
    {
        var draft = ProductDraft.From(View("Hold A"));

        Assert.False(draft.ToWallEdit().SetMembers.HasValue);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void OwnNames_StartFromTheNamesShownNow()
    {
        var draft = ProductDraft.From(View("1/2", "2/2"));
        draft.Count = 3;

        draft.UseNaming(SetNaming.Own);

        Assert.Equal("1/3\n2/3\n3/3", draft.OwnNames);
    }

    private static HoldProductView View(params string[] names) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Euro Holds", "Crimp", null, null)
        {
            SetMembers = [.. names.Zip([A, B, C], (n, id) => new HoldSetMember(id, n))],
        };
}
