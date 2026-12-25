// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>The answer to a change of the draft. Not <see cref="Stored"/>: somebody else changed it in between, named here.</summary>
public sealed record GymMapSaved(bool Stored, int Revision, string? ChangedBy, DateTimeOffset? ChangedAt);
