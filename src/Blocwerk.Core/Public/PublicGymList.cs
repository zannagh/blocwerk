// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>One page of the gyms by name; <see cref="NextPage"/> is null on the last one.</summary>
public sealed record PublicGymList(IReadOnlyList<PublicGym> Gyms, int? NextPage);
