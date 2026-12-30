// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>One standing boulder with its section, for a link to it.</summary>
public sealed record PublicGymBoulder(Guid GymId, Guid SectionId, string SectionName, PublicSectionBoulder Boulder, DateOnly? NextReset = null);
