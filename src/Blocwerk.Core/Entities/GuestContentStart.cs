// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// From when on the comments of people who do not share their info are shown to guests of a public wall, under a made-up
/// name. Older ones were written while their text was promised to stay with the members. One row
/// (<see cref="SingletonId"/>), written by the migration that brought the feature; without it none of them is shown.
/// </summary>
public class GuestContentStart
{
    /// <summary>The key of the only row.</summary>
    public const int SingletonId = 1;

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = SingletonId;

    /// <summary>Comments written at or after this moment are shown.</summary>
    public DateTimeOffset CommentsFrom { get; set; }
}
