// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One boulder of a section, for its page.</summary>
/// <param name="Boulder">The boulder.</param>
/// <param name="GymId">The gym.</param>
/// <param name="SectionId">The section.</param>
/// <param name="SectionName">The section's name.</param>
/// <param name="SectionIsArchived">Whether the section is closed: read, and nothing more.</param>
/// <param name="AddedBy">Who added it: only somebody who shares their info in gyms, else null. No made-up name, since the boulder's own name may tell whose it is.</param>
/// <param name="AddedByReader">Whether the reader added it.</param>
/// <param name="MayEdit">Whether the reader may change and archive it.</param>
/// <param name="MayBringBack">Whether the reader may bring it back from the archive.</param>
/// <param name="MayTakePart">Whether the reader may log, rate and write there now.</param>
/// <param name="MayModerate">Whether the reader may delete anybody's comments and clips there.</param>
/// <param name="MayBar">Whether the reader is an admin of the gym, who may bar people from it.</param>
/// <param name="ReaderNaming">How others see the reader there.</param>
public sealed record SectionBoulderDetail(
    SectionBoulderView Boulder, Guid GymId, Guid SectionId, string SectionName, bool SectionIsArchived, string? AddedBy, bool AddedByReader, bool MayEdit,
    bool MayBringBack, bool MayTakePart, bool MayModerate, bool MayBar, SectionNaming ReaderNaming);
