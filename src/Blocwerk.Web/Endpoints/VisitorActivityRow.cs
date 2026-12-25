// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>One activity row of a public wall.</summary>
/// <param name="Type">What happened: <c>AttemptLogged</c>, <c>BoulderCreated</c>, <c>BoulderRevised</c>, <c>CommentAdded</c> or <c>BetaVideoUploaded</c>.</param>
/// <param name="On">The day (UTC); never the time.</param>
/// <param name="Name">The person's name, or this answer's made-up one.</param>
/// <param name="MadeUp">True when the name is made up.</param>
/// <param name="Tick">For a climb, how it went: <c>Attempt</c>, <c>Send</c> or <c>Flash</c>.</param>
/// <param name="Boulder">The boulder's name.</param>
/// <param name="Grade">The boulder's grade.</param>
public sealed record VisitorActivityRow(string Type, DateOnly On, string Name, bool MadeUp, string? Tick, string Boulder, string? Grade)
{
    internal static IReadOnlyList<VisitorActivityRow> Of(IReadOnlyList<PublicGuestActivity> rows) =>
        rows.Select(a => new VisitorActivityRow(a.Type.ToString(), a.On, a.Person.Name, a.Person.MadeUp, a.Tick?.ToString(), a.Boulder, a.Grade)).ToList();
}
