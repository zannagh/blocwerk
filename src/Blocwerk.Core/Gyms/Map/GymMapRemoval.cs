// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A section a draft removes for good: publishing closes it, and its boulders go to <paramref name="MoveTo"/> or, without one, to the archive.</summary>
public sealed record GymMapRemoval(Guid SectionId, Guid? MoveTo);
