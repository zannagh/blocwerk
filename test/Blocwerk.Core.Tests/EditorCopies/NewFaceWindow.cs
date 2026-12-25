// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the tests of the editor in a window of its own share.</summary>
internal static class NewFaceWindow
{
    /// <summary>Switches the new editor on for <see cref="EditorWall.WallId"/>, which is the training project's id too.</summary>
    public static void SwitchOn(IServiceCollection services) => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
        .Build()));

    /// <summary>The elements with the class <paramref name="name"/> among theirs.</summary>
    public static List<LiveElement> OfClass(PageCopy copy, string name) =>
        [.. copy.Page.Elements.Where(e => e["class"].Split(' ').Contains(name))];

    /// <summary>The way out of the window on a wide screen.</summary>
    public static LiveElement? Leave(LivePage page, string word) =>
        page.Find("click", e => e["class"].Contains("wall-top-text", StringComparison.Ordinal) && e.Text == word);
}
