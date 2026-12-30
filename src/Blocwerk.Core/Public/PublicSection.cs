// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>An open section and what stands there now, the latest set first.</summary>
public sealed record PublicSection(Guid Id, Guid GymId, string Name, IReadOnlyList<PublicSectionBoulder> Boulders, DateOnly? NextReset = null);
