// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Pull;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>What a hold's suggested pull direction is worth, in the words the browser's arrows go by (pull-arrow-fit.js).</summary>
public static class HoldPullSuggestion
{
    /// <summary>A direction to rely on, mostly.</summary>
    public const string Sure = "sure";

    /// <summary>A guess, drawn dashed.</summary>
    public const string Unsure = "unsure";

    /// <summary>The model found no direction: a "?".</summary>
    public const string None = "none";

    /// <summary>The mark of <paramref name="hold"/>'s suggestion, or null when it has none or somebody set a direction.</summary>
    public static string? MarkOf(Hold hold) => hold.GetProposedPull() is null
        ? null
        : hold.ProposedPullCertainty switch
        {
            >= PullMarks.Plain => Sure,
            >= PullMarks.Unsure => Unsure,
            _ => None,
        };
}
