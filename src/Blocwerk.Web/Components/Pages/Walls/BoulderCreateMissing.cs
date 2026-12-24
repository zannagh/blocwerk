// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>What a new boulder still needs while "Save as Draft" or "Publish" is disabled. A draft needs a name only.</summary>
public static class BoulderCreateMissing
{
    /// <summary>The line under the buttons.</summary>
    /// <param name="name">The name typed so far.</param>
    /// <param name="holds">How many holds are chosen.</param>
    /// <returns>What is missing, or null when both buttons work.</returns>
    public static string? Text(string? name, int holds) => (string.IsNullOrWhiteSpace(name), holds == 0) switch
    {
        (true, true) => "Give it a name to save it, and choose at least one hold to publish it.",
        (true, false) => "Give it a name.",
        (false, true) => "Choose at least one hold to publish it.",
        _ => null,
    };
}
