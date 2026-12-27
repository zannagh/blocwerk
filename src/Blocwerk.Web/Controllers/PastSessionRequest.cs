// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/me/sessions/past</c>.</summary>
public sealed partial class PastSessionRequest
{
    /// <summary>The refusal of a start that is no time, or one without its offset.</summary>
    public const string StartMessage = "startedAt must be a time with its offset, e.g. 2026-12-14T18:00:00+01:00.";

    /// <summary>The refusal of a body without its length.</summary>
    public const string MinutesMessage = "minutes is required.";

    /// <summary>The refusal of a wall on <c>past</c>: a past session on a wall is opened for logging.</summary>
    public const string WallOnlyOpenMessage = "A past session on a wall is opened for logging: use past/open.";

    /// <summary>The refusal of boulders on <c>past/open</c>: they are ticked one by one once it is open.</summary>
    public const string NoBouldersOnOpenMessage = "Tick the boulders once the past session is open, each on its own.";

    /// <summary>The refusal of a boulder without its id.</summary>
    public const string BoulderIdMessage = "boulderId is required.";

    /// <summary>The gym it was in; left out for a session in no gym.</summary>
    public Guid? GymId { get; set; }

    /// <summary>The home wall of a past session opened for logging; not with <see cref="GymId"/>, not on <c>past</c> itself.</summary>
    public Guid? WallId { get; set; }

    /// <summary>
    /// When it started, as ISO 8601 with <c>Z</c> or an offset (<c>2026-12-14T18:00:00+01:00</c>). A time without one is
    /// refused: it would be read in the server's zone.
    /// </summary>
    public string? StartedAt { get; set; }

    /// <summary>How long it lasted, 10 to 720 minutes.</summary>
    public int? Minutes { get; set; }

    /// <summary>Optional replay key, unique per user: the same key again answers the session already added. Never the empty id.</summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>Optional: boulders of the gym climbed in it, at most 100, each once, that hung there on the day of <c>startedAt</c>.</summary>
    public List<PastSessionBoulderRequest?>? Boulders { get; set; }

    /// <summary>The boulders as the service takes them; false with the refusal for one without its id or type.</summary>
    public bool TryBoulders(out List<PastSessionBoulder> boulders, out string? refusal)
    {
        (boulders, refusal) = ([], null);
        foreach (var sent in Boulders ?? [])
        {
            if (sent?.BoulderId is not { } id)
            {
                refusal = BoulderIdMessage;
                return false;
            }

            if (!GymAnswers.IsType(sent.Type, out var type))
            {
                refusal = GymAnswers.TypeMessage;
                return false;
            }

            boulders.Add(new PastSessionBoulder(id, type));
        }

        return true;
    }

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
