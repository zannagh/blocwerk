// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>What people wrote and did on one boulder of a public wall, as one visit shows it. It carries no id of a person or a comment.</summary>
/// <param name="Comments">The comments a visitor may read, oldest first.</param>
/// <param name="Activity">The newest activity on the boulder, newest first.</param>
public sealed record VisitorBoulderResponse(IReadOnlyList<VisitorCommentRow> Comments, IReadOnlyList<VisitorActivityRow> Activity)
{
    internal static VisitorBoulderResponse Of(PublicGuestBoulder boulder) => new(
        boulder.Comments.Select(c => new VisitorCommentRow(c.Author.Name, c.Author.MadeUp, c.Text, c.On)).ToList(),
        VisitorActivityRow.Of(boulder.Activity));
}
