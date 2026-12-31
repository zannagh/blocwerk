// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a <see cref="Entities.GymLogEntry"/> records. Stored as its number; append only.</summary>
public enum GymLogType
{
    /// <summary>An app admin handed the gym to another person (the subject).</summary>
    HandedOver = 0,

    /// <summary>An app admin hid the gym.</summary>
    Hidden = 1,

    /// <summary>An app admin showed the gym again.</summary>
    Shown = 2,

    /// <summary>An admin gave the subject a role (named in the details).</summary>
    MemberSet = 3,

    /// <summary>An admin removed the subject's role, or the subject gave it up.</summary>
    MemberRemoved = 4,

    /// <summary>An app admin deleted the gym; the details keep its name.</summary>
    Deleted = 5,

    /// <summary>The wall's owner or an admin took a wall out of the gym; the details keep the wall's id.</summary>
    WallTakenOut = 6,

    /// <summary>An admin barred the subject from taking part in the gym's sections.</summary>
    Barred = 7,

    /// <summary>An admin lifted the subject's bar.</summary>
    BarLifted = 8,

    /// <summary>A section was added; the details keep its name.</summary>
    SectionAdded = 9,

    /// <summary>A section was renamed; the details keep its new name.</summary>
    SectionRenamed = 10,

    /// <summary>A section was archived; the details keep its name.</summary>
    SectionArchived = 11,

    /// <summary>An archived section was opened again; the details keep its name.</summary>
    SectionReopened = 12,

    /// <summary>An admin took down what the barred subject added to the gym's sections; the details keep how much.</summary>
    ContentTakenDown = 13,

    /// <summary>A section was reset: all its boulders went to the archive. The details keep how many and its name. The time is the boulders' own <c>ArchivedAt</c>.</summary>
    SectionReset = 14,

    /// <summary>An admin let climbers add boulders and mark any as gone.</summary>
    ClimbersMayAdd = 15,

    /// <summary>An admin left adding and archiving boulders to the gym's people again.</summary>
    ClimbersMayNotAdd = 16,

    /// <summary>Somebody marked one boulder as gone; the details keep its id. The time is the boulder's own <c>ArchivedAt</c>.</summary>
    BoulderArchived = 17,

    /// <summary>What the subject had marked as gone was brought back together; the details keep how many and the section's id.</summary>
    BouldersBroughtBack = 18,

    /// <summary>What went with a section's reset was brought back together; the details keep how many and its name.</summary>
    SectionResetUndone = 19,

    /// <summary>The gym's map was published; the details keep the version's number.</summary>
    MapPublished = 20,

    /// <summary>The table of the gym's own grades was saved; the details say how many boulders changed their grade.</summary>
    GradeLevelsChanged = 21,

    /// <summary>The gym switched its own grades on.</summary>
    GradeLevelsOn = 22,

    /// <summary>The gym switched its own grades off.</summary>
    GradeLevelsOff = 23,

    /// <summary>The gym switched "only our own runners" on.</summary>
    OnlyOwnRunnersOn = 24,

    /// <summary>The gym switched "only our own runners" off.</summary>
    OnlyOwnRunnersOff = 25,
}
