// <copyright file="ActionErrorText.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What a page says when something a person clicked fails. A refusal written for them
/// (<see cref="UserFacingException"/>, <see cref="KioskRestrictedException"/>) is shown as it is. Anything else can carry
/// text from the database or raw ids, so it is logged and the page only says what failed.
/// </summary>
internal static class ActionErrorText
{
    /// <summary>The text to show for <paramref name="ex"/>; <paramref name="failed"/> says what failed, e.g. "Merge failed".</summary>
    public static string Describe(Exception ex, ILogger logger, string failed, Guid wallId)
    {
        if (ex is UserFacingException or KioskRestrictedException)
        {
            return $"{failed}: {ex.Message}";
        }

        logger.LogWarning(ex, "{Failed} on wall {WallId}", failed, wallId);
        return ex is UnauthorizedAccessException
            ? $"{failed}: you are not allowed to do this, or you are signed out."
            : $"{failed}. Try again.";
    }
}
