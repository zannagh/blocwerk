// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where a <see cref="Entities.ContentReport"/> stands. Stored as its number; append only.</summary>
public enum ReportStatus
{
    /// <summary>Not handled yet.</summary>
    Open = 0,

    /// <summary>An admin removed the content (or dealt with the boulder or person).</summary>
    Removed = 1,

    /// <summary>An admin found nothing to act on.</summary>
    Dismissed = 2,

    /// <summary>Closed without an admin: reporter and reported turned out to be one person.</summary>
    Withdrawn = 3,
}
