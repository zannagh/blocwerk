// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Controllers;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What reporting, blocking and the report queue say when they fail.</summary>
internal static class ReportErrorText
{
    /// <summary>For content, a person or a report that is gone, or that the person cannot see.</summary>
    public const string Gone = "That is no longer there.";

    /// <summary>For anything unexpected.</summary>
    public const string Failed = "That did not work. Try again.";

    /// <summary>The text to show; an unexpected error is logged and keeps its own text to itself.</summary>
    public static string Of(Exception ex, ILogger logger) =>
        ModerationAnswers.IsGone(ex) ? Gone : ActionErrorText.Sentence(ex, logger, Failed);
}
