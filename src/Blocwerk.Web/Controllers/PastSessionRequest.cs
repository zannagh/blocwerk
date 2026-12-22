// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/me/sessions/past</c>.</summary>
public sealed partial class PastSessionRequest
{
    /// <summary>The refusal of a start that is no time, or one without its offset.</summary>
    public const string StartMessage = "startedAt must be a time with its offset, e.g. 2026-12-14T18:00:00+01:00.";

    /// <summary>The refusal of a body without its length.</summary>
    public const string MinutesMessage = "minutes is required.";

    /// <summary>The gym it was in; left out for a session in no gym.</summary>
    public Guid? GymId { get; set; }

    /// <summary>
    /// When it started, as ISO 8601 with <c>Z</c> or an offset (<c>2026-12-14T18:00:00+01:00</c>). A time without one is
    /// refused: it would be read in the server's zone.
    /// </summary>
    public string? StartedAt { get; set; }

    /// <summary>How long it lasted, 10 to 720 minutes.</summary>
    public int? Minutes { get; set; }

    /// <summary>Optional replay key, unique per user: the same key again answers the session already added. Never the empty id.</summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>The start as the instant it names; false for no time and for one without an offset.</summary>
    public bool TryStart(out DateTimeOffset start)
    {
        start = default;
        return StartedAt is { } text && WithOffset().IsMatch(text)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out start);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex WithOffset();
}
