// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// An imported ascent its user deleted with the activity. The next sync fetches it again from the source, and this row
/// is what keeps it from being imported again. Gone with the import ("disconnect and delete") or the account.
/// </summary>
public class DeletedExternalAscent
{
    public Guid UserId { get; set; }

    public ExternalSource Source { get; set; }

    /// <summary>The source's own id for the ascent, as <see cref="ExternalAscent.ExternalId"/>.</summary>
    [MaxLength(128)]
    public required string ExternalId { get; set; }
}
