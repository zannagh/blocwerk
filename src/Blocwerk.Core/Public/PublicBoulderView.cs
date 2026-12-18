// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Core.Public;

/// <summary>
/// What the static page of a boulder on a public wall shows a visitor: the wall, the boulder, the wall's holds (to draw
/// the boulder on its panels), and the visit's comments and clips, people as this visit names them.
/// </summary>
/// <param name="Wall">The wall's <c>Public</c> document.</param>
/// <param name="Boulder">The published, unarchived boulder.</param>
/// <param name="Holds">The wall's live holds, from its <c>Public</c> holds document.</param>
/// <param name="Comments">The boulder's comments for this visit: whole for people who share their info, skeletons otherwise.</param>
/// <param name="Videos">The clips a visitor may watch.</param>
/// <param name="Visit">The visit's token, for the avatar route of this visit.</param>
public sealed record PublicBoulderView(
    WallDocument Wall,
    BouldersDocumentBoulder Boulder,
    IReadOnlyList<HoldsDocumentHold> Holds,
    IReadOnlyList<PublicComment> Comments,
    IReadOnlyList<PublicVideo> Videos,
    string Visit);
