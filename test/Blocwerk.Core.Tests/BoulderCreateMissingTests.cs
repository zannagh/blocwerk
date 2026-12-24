// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests;

/// <summary>The line under the disabled buttons of a new boulder.</summary>
public sealed class BoulderCreateMissingTests
{
    [Theory]
    [InlineData(null, 0, "Give it a name to save it, and choose at least one hold to publish it.")]
    [InlineData("  ", 3, "Give it a name.")]
    [InlineData("Traverse", 0, "Choose at least one hold to publish it.")]
    [InlineData("Traverse", 1, null)]
    public void TheLine_NamesWhatIsMissing(string? name, int holds, string? expected) =>
        Assert.Equal(expected, BoulderCreateMissing.Text(name, holds));
}
