// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>The gym a public wall is in, as a visitor reads it.</summary>
/// <param name="Id">The gym.</param>
/// <param name="Name">Its name.</param>
public sealed record PublicWallGymView(Guid Id, string Name);
