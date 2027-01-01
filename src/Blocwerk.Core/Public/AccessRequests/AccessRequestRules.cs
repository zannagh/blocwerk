// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>The limits of Request Access, and the check of what a requester may write.</summary>
public static class AccessRequestRules
{
    /// <summary>New requests one account may make in <see cref="NewRequestWindow"/>.</summary>
    public const int NewPerAccountPerDay = 5;

    /// <summary>Open requests one wall takes; beyond that it is "not taking requests right now".</summary>
    public const int PendingPerWall = 50;

    /// <summary>The line an admin reads for a requester who shares nothing and gave no name.</summary>
    public const string PrivateName = "Someone who keeps their name private";

    /// <summary>The window of <see cref="NewPerAccountPerDay"/>.</summary>
    public static readonly TimeSpan NewRequestWindow = TimeSpan.FromDays(1);

    /// <summary>How long after a decline the same account may ask the same wall again.</summary>
    public static readonly TimeSpan CoolDown = TimeSpan.FromDays(30);

    /// <summary>At most one push to a wall's admins in this time.</summary>
    public static readonly TimeSpan PushInterval = TimeSpan.FromHours(1);

    /// <summary>Trims the requester's texts, refuses a long or prohibited one, and turns an empty one into null.</summary>
    /// <param name="note">The note to the admins.</param>
    /// <param name="shownName">The name to show the admins.</param>
    /// <returns>The cleaned texts.</returns>
    /// <exception cref="UserFacingException">A text is too long, or holds a word that is not allowed.</exception>
    public static (string? Note, string? ShownName) Clean(string? note, string? shownName)
    {
        var cleanNote = Trim(note);
        var cleanName = shownName is not null && DisplayNameRules.ShowsNothing(shownName) ? null : Trim(shownName);
        if (cleanNote is { Length: > WallAccessRequest.NoteMaxLength })
        {
            throw new UserFacingException($"The note can be at most {WallAccessRequest.NoteMaxLength} characters.");
        }

        if (cleanName is { Length: > WallAccessRequest.ShownNameMaxLength })
        {
            throw new UserFacingException($"The name can be at most {WallAccessRequest.ShownNameMaxLength} characters.");
        }

        ProhibitedWordList.EnsureAllowed(cleanNote, cleanName);
        return (cleanNote, cleanName);
    }

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
