// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <summary>The highlight "Not checked yet" of a training photo: the holds nobody has looked at since they were detected.</summary>
public static class TrainingUncheckedHighlight
{
    private const string QuestionMark = "M8 9a4 4 0 1 1 5.5 3.7c-1 .4-1.5 1.1-1.5 2.3M12 19.5v.01";

    /// <summary>The highlight, also with no hold.</summary>
    /// <param name="holds">The holds not checked yet.</param>
    /// <returns>The highlight.</returns>
    public static WallHighlight Of(IReadOnlyList<Guid> holds) => new(
        "unchecked",
        "Not checked yet",
        "Holds nobody has looked at yet",
        "Every hold was checked",
        "not checked yet",
        [new WallHighlightChip("open", "Not checked", "not checked yet", "Nobody has checked it yet", new("#ffc94d", [], QuestionMark), holds)]);
}
