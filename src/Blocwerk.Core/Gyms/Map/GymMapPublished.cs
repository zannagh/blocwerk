// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>The answer to publishing. Not <see cref="Stored"/>: somebody else changed the draft in between, named here.</summary>
public sealed record GymMapPublished(bool Stored, int Revision, int? Number, string? ChangedBy, DateTimeOffset? ChangedAt);
