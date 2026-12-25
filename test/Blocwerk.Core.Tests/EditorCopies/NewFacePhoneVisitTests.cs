// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>On a wall with one photo the same component shows the wall and edits it, so a visit must not leave anything open for the next.</summary>
public sealed class NewFacePhoneVisitTests
{
    [Theory]
    [InlineData("More", "wall-sheet", true)]
    [InlineData("Layers and highlights", "wall-layers is-open", true)]
    [InlineData("More", "wall-sheet", false)]
    [InlineData("Layers and highlights", "wall-layers is-open", false)]
    public async Task AMenuLeftOpen_IsClosedAtTheNextVisit(string button, string menu, bool phone)
    {
        await using var copy = await OpenAsync(editing: true, phone);
        await TapAsync(copy, button);
        Assert.Contains(copy.Page.Elements, e => e["class"] == menu);

        await copy.GiveAsync("leave", Wall(copy, editing: false));
        await copy.GiveAsync("edit again", Wall(copy, editing: true));

        Assert.Contains(copy.Page.Elements, e => e["class"] == "wall-top");
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == menu);
    }

    [Theory]
    [InlineData("More", "wall-sheet")]
    [InlineData("Layers and highlights", "wall-layers is-open")]
    public async Task AMenuOpenedRightAway_StaysOpen(string button, string menu)
    {
        await using var copy = await OpenAsync(editing: false);
        var tapped = false;
        copy.WhilePhoneIsAsked(async () =>
        {
            await TapAsync(copy, button);
            tapped = true;
        });

        await copy.GiveAsync("edit", Wall(copy, editing: true));

        Assert.True(tapped);
        Assert.Contains(copy.Page.Elements, e => e["class"] == menu);
    }

    [Fact]
    public async Task AToolPickedRightAway_StaysPicked()
    {
        await using var copy = await OpenAsync(editing: false);
        copy.WhilePhoneIsAsked(() => copy.FireAsync("pick Shape", "click", p => p.Find("click", e => e["data-group"] == "Shape"), new MouseEventArgs()));

        await copy.GiveAsync("edit", Wall(copy, editing: true));

        Assert.Equal("true", Assert.Single(copy.Page.Elements, e => e["data-group"] == "Shape")["aria-pressed"]);
    }

    [Fact]
    public async Task TheBar_ForgetsTheToolOfTheVisitBefore()
    {
        await using var copy = await OpenAsync(editing: true);
        await copy.PressAsync("Pipette");
        Assert.Contains("Copy look", Colour(copy), StringComparison.Ordinal);

        await copy.GiveAsync("leave", Wall(copy, editing: false));
        copy.WhilePhoneIsAsked(async () => await Task.Yield());      // an answer at once would draw the page only once
        await copy.GiveAsync("edit again", Wall(copy, editing: true));

        Assert.Equal("Colour", Colour(copy).Trim());
    }

    [Fact]
    public async Task WhatWasUndone_IsNotSaidAgainAtTheNextVisit()
    {
        await using var copy = await OpenAsync(editing: true);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(EditorWall.Plain);
        await copy.PressAsync("Undo");
        Assert.StartsWith("Undone: deleting", Said(copy), StringComparison.Ordinal);

        await copy.GiveAsync("leave", Wall(copy, editing: false));
        await copy.GiveAsync("edit again", Wall(copy, editing: true));

        Assert.Empty(Said(copy));
    }

    private static string Said(PageCopy copy) => Assert.Single(copy.Page.Elements, e => e["class"] == "wall-said").Text.Trim();

    private static string Colour(PageCopy copy) => Assert.Single(copy.Page.Elements, e => e["data-group"] == "Colour").Text;

    private static Task<PageCopy> OpenAsync(bool editing, bool phone = true) => PageCopy.OpenAsync<WallPhotoEditor>(
        c => Wall(c, editing),
        services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
            .Build())),
        phone);

    private static Task TapAsync(PageCopy copy, string button) =>
        copy.FireAsync($"open {button}", "click", p => p.Find("click", e => e.Tag == "button" && e["aria-label"] == button), new MouseEventArgs());

    private static Dictionary<string, object?> Wall(PageCopy copy, bool editing)
    {
        var given = EditorPlaces.Panel(copy, EditorWall.Panel, EditorWall.Holds());
        given[nameof(WallPhotoEditor.CanEdit)] = editing;
        given[nameof(WallPhotoEditor.Page)] = new WallEditorPage(1, 1, false, copy.Host("Close"), copy.Host<int>("Step"), default);
        return given;
    }
}
