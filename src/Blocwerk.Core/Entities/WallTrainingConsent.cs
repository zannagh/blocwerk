// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The wall's owner agreed that training photos may be made from the wall's panel photos. No row means no, the default.
/// It counts only while <see cref="GivenByUserId"/> still owns the wall: a new owner has not agreed.
/// </summary>
public class WallTrainingConsent
{
    [Key]
    public Guid WallId { get; set; }

    public Wall Wall { get; set; } = null!;

    /// <summary>The owner who agreed.</summary>
    public Guid GivenByUserId { get; set; }

    public DateTimeOffset GivenAt { get; set; }

    /// <summary>Which text was accepted (<c>TrainingWallStatement.Version</c>).</summary>
    public int TextVersion { get; set; }
}
