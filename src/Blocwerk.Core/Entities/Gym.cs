// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A public place people climb at: a gym, later a crag. It contains walls (<see cref="Wall.GymId"/>, its spray walls) and
/// is maintained by its owner and the admins they name (<see cref="GymMember"/>). Unlike a home wall it has an address.
/// </summary>
public class Gym
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 256;

    /// <summary>The longest address.</summary>
    public const int AddressMaxLength = 512;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(NameMaxLength)]
    public required string Name { get; set; }

    public GymKind Kind { get; set; }

    /// <summary>Street and town as one text; the duplicate check looks for the town in it.</summary>
    [MaxLength(AddressMaxLength)]
    public required string Address { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>The maintainer: whoever added the gym, until an app admin hands it to someone else. Always an admin member too.</summary>
    public Guid OwnerId { get; set; }

    [ForeignKey(nameof(OwnerId))]
    public User Owner { get; set; } = null!;

    /// <summary>The same gym on TopLogger, when known.</summary>
    public Guid? ExternalGymId { get; set; }

    [ForeignKey(nameof(ExternalGymId))]
    public ExternalGym? ExternalGym { get; set; }

    /// <summary>
    /// Set by an app admin (moderation): the gym is in no list or search, only its admins and app admins read it, and
    /// its walls are no longer public through it.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Whether any signed-in climber adds boulders to the gym's sections and marks any there as gone. <b>Default false</b>: only
    /// the gym's admins and moderators do. Read through <c>GymClimberAccess</c>.
    /// </summary>
    public bool ClimbersAddBoulders { get; set; }

    /// <summary>Whether the gym grades in levels of its own (<see cref="GymGradeLevel"/>); off, the levels rest.</summary>
    public bool UsesGradeLevels { get; set; }

    /// <summary>"Only our own runners", for every wall of the gym (<see cref="Wall.OnlyOwnRunners"/>).</summary>
    public bool OnlyOwnRunners { get; set; }

    /// <summary>The IANA name of the gym's time zone, taken with the first date of its setting plan.</summary>
    [MaxLength(64)]
    public string? TimeZoneId { get; set; }

    /// <summary>By when setting is usually finished; null for the default.</summary>
    public TimeOnly? SettingFinishBy { get; set; }

    /// <summary>
    /// When an app admin deleted the gym for good; null for a gym that is there. A removed gym keeps only what the climbs
    /// logged in it need (names and grades) and is read by nobody but the climber whose log names it.
    /// </summary>
    public DateTimeOffset? RemovedAt { get; set; }

    /// <summary>The app admin who deleted it.</summary>
    public Guid? RemovedByUserId { get; set; }

    /// <summary>
    /// When an app admin looked at this newly opened gym ("Looks fine" or "Hide the gym"); null while it waits for that.
    /// A gym an app admin opened counts as looked at.
    /// </summary>
    public DateTimeOffset? LookedAtAt { get; set; }

    /// <summary>Who looked at it; null for the gyms from before this was kept.</summary>
    public Guid? LookedAtById { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<GymMember> Members { get; set; } = [];

    public ICollection<Wall> Walls { get; set; } = [];
}
