// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Leaving the editor with unsaved changes: which ways ask, and that the page hears of the changes.</summary>
public sealed class UnsavedHoldsGuardTests
{
    private static readonly Uri Wall = new("https://blocwerk.test/walls/1?page=2");

    [Theory]
    [InlineData("https://blocwerk.test/walls", true, false)]
    [InlineData("https://blocwerk.test/walls", false, false)]                    // the back button, or a button of the page
    [InlineData("https://blocwerk.test/walls/1?page=3", false, true)]            // the page stays
    [InlineData("https://blocwerk.test/account/logout?ticket=x", false, true)]   // the server ends the session: it waits for nobody
    [InlineData("https://blocwerk.test/account/logout?ended=true", false, true)]
    [InlineData("https://blocwerk.test/account/logout", true, false)]            // somebody chose it
    [InlineData("https://elsewhere.test/walls/1", false, false)]
    public void OnlyWhatLosesNothing_OrMayNotWait_GoesUnasked(string to, bool byLink, bool unasked) =>
        Assert.Equal(unasked, UnsavedHoldsGuard.GoesUnasked(Wall, new Uri(to), byLink));

    [Fact]
    public async Task TheEditor_SaysWhenChangesComeAndGo()
    {
        var told = new List<bool>();
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(c =>
        {
            var given = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            given[nameof(WallPhotoEditor.OnUnsavedChanged)] = (Func<bool, Task>)(unsaved =>
            {
                told.Add(unsaved);
                return Task.CompletedTask;
            });
            return given;
        });
        await copy.PressAsync("Select / Move");
        await copy.TapAsync(EditorWall.Circle);
        Assert.Empty(told);

        await copy.PressAsync("Foot");
        await copy.PressAsync("Hand");
        Assert.Equal([true], told);

        await copy.PressAsync("Discard");
        Assert.Equal([true, false], told);
    }
}
