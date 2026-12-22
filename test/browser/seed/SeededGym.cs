// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Browser.Seed;

/// <summary>The gym with sections (<see cref="SeedGym"/>).</summary>
/// <param name="Id">The gym.</param>
/// <param name="Name">Its name.</param>
/// <param name="Sections">Its sections by name.</param>
/// <param name="Boulders">Two boulders: "climbed", which has logs, stars and grade votes, and "fresh", which has nothing.</param>
internal sealed record SeededGym(Guid Id, string Name, Dictionary<string, Guid> Sections, Dictionary<string, Guid> Boulders);
