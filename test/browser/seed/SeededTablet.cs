// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Browser.Seed;

/// <summary>The tablet wall, the PIN all its members have, and the members (<see cref="SeedTabletPin"/>).</summary>
internal sealed record SeededTablet(Guid WallId, string Pin, List<SeededUser> Members);
