// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>That a person read what their training photos are used for: which version of the text, and when.</summary>
public class TrainingNoticeRead
{
    [Key]
    public Guid UserId { get; set; }

    /// <summary>The version of the text they read; a newer text is shown to them again.</summary>
    public int TextVersion { get; set; }

    public DateTimeOffset ReadAt { get; set; }
}
