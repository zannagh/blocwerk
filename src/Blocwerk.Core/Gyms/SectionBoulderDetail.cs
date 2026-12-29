// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Gyms;

/// <summary>One boulder of a section, for its page.</summary>
/// <param name="Boulder">The boulder.</param>
/// <param name="GymId">The gym.</param>
/// <param name="SectionId">The section.</param>
/// <param name="SectionName">The section's name.</param>
/// <param name="SectionIsArchived">Whether the section is closed: read, and nothing more.</param>
/// <param name="AddedBy">Who added it: only somebody who shares their info in gyms, else null. No made-up name, since the boulder's own name may tell whose it is.</param>
/// <param name="AddedByReader">Whether the reader added it.</param>
/// <param name="MayEdit">Whether the reader may change it.</param>
/// <param name="MayGrade">Whether the reader may change its grade too: the people who run the gym.</param>
/// <param name="MayArchive">Whether the reader may mark it as gone: also somebody else's, where the gym lets climbers.</param>
/// <param name="MayBringBack">Whether the reader may bring it back from the archive.</param>
/// <param name="GoneBySamePerson">
/// For the people who run the gym, when somebody who doesn't marked it as gone: how many are gone because of that person since 7 days
/// before it, this one included. Else 0. It does not say who.
/// </param>
/// <param name="MayTakePart">Whether the reader may log, rate and write there now.</param>
/// <param name="MayModerate">Whether the reader may delete anybody's comments and clips there.</param>
/// <param name="MayBar">Whether the reader is an admin of the gym, who may bar people from it.</param>
/// <param name="ReaderNaming">How others see the reader there.</param>
/// <param name="MyStyles">The reader's own vote on its styles and hold types, or null.</param>
/// <param name="MaySayStyles">Whether the reader may vote on them now.</param>
/// <param name="HiddenStyles">What the gym does not show, for the people who run it; null for anybody else.</param>
/// <param name="Levels">The levels it can have while the gym's own grades are on, the easiest first; else null.</param>
public sealed record SectionBoulderDetail(
    SectionBoulderView Boulder, Guid GymId, Guid SectionId, string SectionName, bool SectionIsArchived, string? AddedBy, bool AddedByReader, bool MayEdit,
    bool MayGrade, bool MayArchive, bool MayBringBack, int GoneBySamePerson, bool MayTakePart, bool MayModerate, bool MayBar, SectionNaming ReaderNaming,
    SectionStyleChoice? MyStyles = null, bool MaySayStyles = false, SectionStyleChoice? HiddenStyles = null,
    IReadOnlyList<GymGradeLevel>? Levels = null);
