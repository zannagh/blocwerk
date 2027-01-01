// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A signed-in stranger's request to join a public wall. One row is one ask: an approval or a decline ends it for good, and a
/// new ask (after the cool-down) is a new row. The row is also the audit record of the decision: who decided, when, which row.
/// </summary>
public class WallAccessRequest
{
    /// <summary>The longest note a requester may add.</summary>
    public const int NoteMaxLength = 280;

    /// <summary>The longest name a requester may give for the admins to see.</summary>
    public const int ShownNameMaxLength = 40;

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    public Wall Wall { get; set; } = null!;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public AccessRequestStatus Status { get; set; } = AccessRequestStatus.Pending;

    /// <summary>Gets or sets the requester's note to the admins; word-filtered, reportable.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// Gets or sets the name the requester chose to show the admins. Used only when their account does not share its info
    /// on public walls (<c>PublicSharingConsent</c>); never the e-mail.
    /// </summary>
    public string? ShownName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requester was told before sending that the wall's admins see their account's
    /// name and e-mail address. False for a request made before that was said, or by an app that does not say it.
    /// </summary>
    public bool ShowsAccount { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gets or sets when the admins were last pushed about this row; at most one push per wall an hour.</summary>
    public DateTimeOffset? AdminsNotifiedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Gets or sets the admin who decided.</summary>
    public Guid? DecidedByUserId { get; set; }

    /// <summary>Gets or sets the role an approval gave.</summary>
    public WallRole? GrantedRole { get; set; }
}
