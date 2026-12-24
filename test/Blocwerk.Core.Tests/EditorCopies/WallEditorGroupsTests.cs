// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.Toolbar;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>On a phone the toolbar is spread over five tools, More and the Layers menu: none of its controls may be lost there.</summary>
public sealed class WallEditorGroupsTests
{
    [Fact]
    public async Task EveryControlOfTheToolbar_HasOnePlaceOnAPhone()
    {
        await using var copy = await EditorPlaces.PanelAsync();
        var toolbar = (ToolbarSpec)typeof(WallPhotoEditor)
            .GetProperty("Toolbar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(copy.Component)!;
        var controls = toolbar.Groups.SelectMany(g => g.Items).ToList();

        string[] places = [.. WallEditorGroups.Bar.SelectMany(g => g.Items), .. WallEditorGroups.Top, .. WallEditorGroups.More, .. WallEditorGroups.Layers];
        Assert.Equal(controls.Select(i => i.Id).Order(StringComparer.Ordinal), places.Order(StringComparer.Ordinal));

        // The bar only picks tools; a command or a switch in it would do nothing.
        var tools = controls.Where(i => i.Kind == ToolbarItemKind.Tool).Select(i => i.Id).ToHashSet();
        Assert.All(WallEditorGroups.Bar.SelectMany(g => g.Items), id => Assert.Contains(id, tools));
    }
}
