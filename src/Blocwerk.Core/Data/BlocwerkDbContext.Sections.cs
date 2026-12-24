// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Data;

/// <summary>
/// The stamp that opens one gym section (<see cref="WallKind.Section"/>). The wall query filter leaves every section out,
/// for the gym's own people and with no user too, except the one stamped here: a read or a write that never heard of
/// sections finds none, instead of finding all of them.
/// </summary>
public partial class BlocwerkDbContext
{
    /// <summary>The check that a section has a gym: a gym with sections cannot be deleted from under them.</summary>
    public const string SectionHasGymConstraint = "CK_Walls_SectionHasGym";

    /// <summary>
    /// The check that a section is always in update mode (<see cref="Entities.Wall.UnderMaintenance"/>). It means nothing here,
    /// but a version from before sections takes one for a public wall of its gym, and shows no wall in update mode to anybody
    /// outside: so going back to such a version opens no section, and nobody can switch it off there. Nor can anybody take it
    /// over: deleting an account ends the update mode it holds, and would fail as a whole on a section's.
    /// </summary>
    public const string SectionInUpdateModeConstraint = "CK_Walls_SectionInUpdateMode";

    /// <summary>The section this context may see, or null for none.</summary>
    public Guid? OpenSectionId { get; private set; }

    /// <summary>What the context may do there; meaningless without <see cref="OpenSectionId"/>.</summary>
    public SectionAccess OpenSectionAccess { get; private set; }

    /// <summary>Opens one section. Only <see cref="Access.GymClimberAccess"/> calls this, after its check (a guard test fails otherwise).</summary>
    /// <param name="sectionId">The section.</param>
    /// <param name="access">What was granted.</param>
    /// <exception cref="InvalidOperationException">The context is a visitor's, which no section is ever opened on.</exception>
    internal void OpenSection(Guid sectionId, SectionAccess access)
    {
        if (PublicOnly)
        {
            throw new InvalidOperationException("A gym section can't be opened on a public-only context.");
        }

        (OpenSectionId, OpenSectionAccess) = (sectionId, access);
    }
}
