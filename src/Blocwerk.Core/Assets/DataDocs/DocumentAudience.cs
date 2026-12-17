// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// The audience classes the data documents are built, stored and served for (Phase 3 plan §1). The members' and setters'
/// documents may be the same bytes today; they stay separate classes, so a later difference cannot leak across. A sha is served only
/// under the caller's own class, so a document never reaches a class it was not built for, even by a known sha.
/// </summary>
public enum DocumentAudience
{
    /// <summary>The wall's owner, admins and moderators (the feed's Setters audience): drafts.</summary>
    Setters,

    /// <summary>A plain member of the wall: drafts, as the Server pages show them to every member.</summary>
    Members,

    /// <summary>A share-link viewer who is not a member, signed in or not: no drafts.</summary>
    Outsider,

    /// <summary>
    /// A kiosk tablet on its own wall, whoever it acts as (an acting setter included): built like
    /// <see cref="Outsider"/>, because one partition on the tablet serves every identity it can take.
    /// </summary>
    Kiosk,

    /// <summary>
    /// A reader of a public wall with no other grant on it: nobody signed in, or a signed-in stranger. Stricter than
    /// <see cref="Outsider"/> and the kiosk: the wall, its holds and its published boulders, with no person in them (no
    /// comments, videos, gallery, members, user ids, names or e-mail; the byline reads "a setter"). Never a read-only
    /// <c>Guest</c>, which sees what a member sees.
    /// </summary>
    Public,
}
