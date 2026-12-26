// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Core.Public;

/// <summary>A gym with its open sections by name, and its published map; no boulder and no person.</summary>
public sealed record PublicGymDetail(PublicGym Gym, IReadOnlyList<GymSectionCard> Sections, GymMapDocument? Map);
