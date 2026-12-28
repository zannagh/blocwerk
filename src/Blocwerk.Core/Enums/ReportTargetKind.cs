// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a <see cref="Entities.ContentReport"/> is about. Stored as its number; append only.</summary>
public enum ReportTargetKind
{
    /// <summary>A comment on a boulder (<see cref="Entities.BoulderComment"/>).</summary>
    Comment = 0,

    /// <summary>A beta video on a boulder (<see cref="Entities.BetaVideo"/>).</summary>
    BetaVideo = 1,

    /// <summary>A photo in the wall's gallery (<see cref="Entities.WallImage"/>).</summary>
    GalleryImage = 2,

    /// <summary>A boulder: its name, description, rule or photo.</summary>
    Boulder = 3,

    /// <summary>A person: their profile name or avatar, or their behaviour on the wall.</summary>
    Person = 4,

    /// <summary>A request to join a public wall (<see cref="Entities.WallAccessRequest"/>): its note, reported by the wall's admins.</summary>
    AccessRequest = 5,

    /// <summary>A gym (<see cref="Entities.Gym"/>): its name or address, or that it is no such gym. For app admins only.</summary>
    Gym = 6,

    /// <summary>A message in a grade dispute's discussion (<see cref="Entities.GradeDiscussionMessage"/>).</summary>
    DisputeMessage = 7,
}
