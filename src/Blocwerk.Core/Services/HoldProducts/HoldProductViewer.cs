// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Who reads a shared product, for its approval rules: its creator and app admins see everything (a waiting product's
/// picture and link, a proposed change); everyone else, signed in or not, sees only what is approved: a waiting or
/// rejected product's plain name on holds, never its picture or link, and it is not offered to them.
/// </summary>
/// <param name="UserId">The reader, or <see cref="Guid.Empty"/> for nobody signed in (a share link, a document).</param>
/// <param name="IsAppAdmin">True for an app admin.</param>
public sealed record HoldProductViewer(Guid UserId, bool IsAppAdmin)
{
    /// <summary>Nobody in particular: what a document or a share link may show.</summary>
    public static HoldProductViewer Public { get; } = new(Guid.Empty, false);

    /// <summary>Whether this reader sees everything of a product created by <paramref name="createdBy"/>.</summary>
    public bool SeesAllOf(Guid? createdBy) => IsAppAdmin || (UserId != Guid.Empty && createdBy == UserId);

    /// <summary>Whether a product in <paramref name="approval"/> by <paramref name="createdBy"/> is offered to this reader.</summary>
    public bool IsOffered(HoldApproval approval, Guid? createdBy) => approval == HoldApproval.Approved || SeesAllOf(createdBy);
}
