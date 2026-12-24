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
    [InlineData("More", "wall-sheet")]
    [InlineData("Layers and highlights", "wall-layers")]
    public async Task AMenuLeftOpen_IsClosedAtTheNextVisit(string button, string menu)
    {
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(
            c => Wall(c, editing: true),
            services => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
                .Build())),
            phone: true);
        await copy.FireAsync($"open {button}", "click", p => p.Find("click", e => e.Tag == "button" && e["aria-label"] == button), new MouseEventArgs());
        Assert.Contains(copy.Page.Elements, e => e["class"] == menu);

        await copy.GiveAsync("leave", Wall(copy, editing: false));
        await copy.GiveAsync("edit again", Wall(copy, editing: true));

        Assert.Contains(copy.Page.Elements, e => e["class"] == "wall-top");
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == menu);
    }

    private static Dictionary<string, object?> Wall(PageCopy copy, bool editing)
    {
        var given = EditorPlaces.Panel(copy, EditorWall.Panel, EditorWall.Holds());
        given[nameof(WallPhotoEditor.CanEdit)] = editing;
        given[nameof(WallPhotoEditor.Page)] = new WallEditorPage(1, 1, false, copy.Host("Close"), copy.Host<int>("Step"), default);
        return given;
    }
}
