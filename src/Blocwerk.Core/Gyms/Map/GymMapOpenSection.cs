// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>An open section of the gym, and how many boulders it has.</summary>
public sealed record GymMapOpenSection(Guid Id, string Name, int Boulders);
