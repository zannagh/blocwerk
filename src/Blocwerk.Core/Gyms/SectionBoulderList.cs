// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A section with its boulders, for its page.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="SectionId">The section.</param>
/// <param name="Name">The section's name.</param>
/// <param name="IsArchived">Whether the section is archived: read, and closed for anything new.</param>
/// <param name="MayAdd">Whether the reader may add boulders there now.</param>
/// <param name="MayManage">Whether the reader runs the gym: they rename, close and reset the section.</param>
/// <param name="Boulders">The boulders, the latest set first; those without a day last.</param>
/// <param name="Mine">The reader's own best result on each of these boulders they logged; nobody else's.</param>
/// <param name="HasArchive">Whether anything stood there before that the reader may see.</param>
/// <param name="LastReset">For whoever runs the gym: the reset they can undo; null when there is none, or the section is closed.</param>
/// <param name="Levels">The levels a new boulder can have while the gym's own grades are on, the easiest first; else null.</param>
public sealed record SectionBoulderList(
    Guid GymId, Guid SectionId, string Name, bool IsArchived, bool MayAdd, bool MayManage,
    IReadOnlyList<SectionBoulderView> Boulders, IReadOnlyDictionary<Guid, AttemptType> Mine,
    bool HasArchive, SectionLastReset? LastReset, IReadOnlyList<GymGradeLevel>? Levels = null);
