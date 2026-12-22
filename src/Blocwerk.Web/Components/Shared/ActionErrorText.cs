// <copyright file="ActionErrorText.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What a page says when something a person clicked fails. A refusal written for them (<see cref="IsForThePerson"/>) is
/// shown as it is. Anything else can carry text from the database or raw ids, so it is logged and the page only says what
/// failed; that also covers a page that is out of date, where only a reload helps.
/// </summary>
internal static class ActionErrorText
{
    /// <summary>For a page that still holds what the person did and would lose it on a reload.</summary>
    public const string TryAgain = "Try again.";

    /// <summary>For a refusal by the access rules: their own text can carry ids.</summary>
    public const string NotAllowed = "You are not allowed to do this, or you are signed out.";

    private const string Reload = "Reload the page and try again.";

    /// <summary>
    /// The text to show for <paramref name="ex"/>; <paramref name="failed"/> says what failed, e.g. "Merge failed", and
    /// <paramref name="advice"/> what helps after an unexpected error: never a reload where it would lose something.
    /// </summary>
    public static string Describe(Exception ex, ILogger logger, string failed, Guid? wallId, string advice = Reload)
    {
        if (IsForThePerson(ex))
        {
            return $"{failed}: {ex.Message}";
        }

        logger.LogWarning(ex, "{Failed} on wall {WallId}", failed, wallId);
        return ex is UnauthorizedAccessException
            ? $"{failed}: you are not allowed to do this, or you are signed out."
            : $"{failed}. {advice}";
    }

    /// <summary>
    /// The same for a page with a sentence of its own for the unexpected: a refusal alone, or
    /// <paramref name="otherwise"/> (<see cref="NotAllowed"/> for a missing right) after the error was logged.
    /// </summary>
    public static string Sentence(Exception ex, ILogger logger, string otherwise)
    {
        if (IsForThePerson(ex))
        {
            return ex.Message;
        }

        logger.LogWarning(ex, "An action failed; the page says {Otherwise}", otherwise);
        return ex is UnauthorizedAccessException ? NotAllowed : otherwise;
    }

    /// <summary>The types whose message is always a sentence for the person; most derive from no common type.</summary>
    private static bool IsForThePerson(Exception ex) => ex
        is UserFacingException
        or KioskRestrictedException
        or GuestReadOnlyException
        or AnonymousWriteException
        or KioskSettingRefusedException
        or ImageRecognitionUnavailableException
        or ContentReportLimitException;
}
