// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>One page of the public walls.</summary>
/// <param name="Walls">The walls of the page, by name.</param>
/// <param name="NextPage">The page to ask for next, or null when this is the last one (or the last one served).</param>
public sealed record PublicWallListPage(IReadOnlyList<PublicWallListItem> Walls, int? NextPage);
