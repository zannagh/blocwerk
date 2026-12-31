// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>One request to join, waiting on a wall of its own, so that answering it changes no other test's pages.</summary>
internal static class SeedAttention
{
    public static void Add(BlocwerkDbContext db, Guid wallId, Guid askerId) =>
        db.WallAccessRequests.Add(new WallAccessRequest { WallId = wallId, UserId = askerId, Note = "I climb here on Tuesdays." });
}
