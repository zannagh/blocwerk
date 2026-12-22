// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Feed;

/// <summary>Builds the delivered envelope (v1) of a stored row: its cursor, its payload, and what hydration found.</summary>
public static class FeedEnvelopes
{
    public static FeedEnvelope Build(WallChange row, Guid epoch, FeedHydrated hydrated, AuthorVisibility visibility)
    {
        var hasContent = FeedHydration.HasContent(row.Kind);
        FeedContent? content = null;
        var tombstone = hasContent && (row.EntityId is not { } id || !hydrated.Content.TryGetValue(id, out content));
        if (visibility.IsPublicReader)
        {
            return Signal(row, epoch, tombstone);
        }

        return new FeedEnvelope
        {
            Cursor = new FeedCursor(epoch, FeedPosition.Of(row)).ToString(),
            WallId = row.WallId,
            BoulderId = row.BoulderId,
            Kind = row.Kind,
            EntityId = row.EntityId,
            At = row.CreatedAt,
            Actor = row.ActorUserId is { } actor
                ? visibility.Describe(hydrated.Authors.GetValueOrDefault(actor), !visibility.MasksUnnamed || hydrated.Kiosk.Names(row))
                : null,
            Data = Parse(row.DataJson),
            Hydrated = content,
            Tombstone = tombstone,
        };
    }

    // The public reader's envelope: which thing changed and where the feed stands, and nothing of it. No actor, no payload
    // and no content, so no name, user id or text can ride on a row; the reader fetches its documents again. The day, not the
    // time, as in those documents: the time would tell when somebody was at the wall.
    private static FeedEnvelope Signal(WallChange row, Guid epoch, bool tombstone) => new()
    {
        Cursor = new FeedCursor(epoch, FeedPosition.Of(row)).ToString(),
        WallId = row.WallId,
        BoulderId = row.BoulderId,
        Kind = row.Kind,
        EntityId = row.EntityId,
        At = PublicDays.Of(row.CreatedAt),
        Tombstone = tombstone,
    };

    /// <summary>
    /// The envelope of a row just committed in this process (<see cref="FeedCommit"/>): ids, kind and payload only, with
    /// <see cref="FeedCommit.Cursor"/>. Never delivered to a client.
    /// </summary>
    public static FeedEnvelope Committed(WallChange row) => new()
    {
        Cursor = FeedCommit.Cursor.ToString(),
        WallId = row.WallId,
        BoulderId = row.BoulderId,
        Kind = row.Kind,
        EntityId = row.EntityId,
        At = row.CreatedAt,
        Data = Parse(row.DataJson),
    };

    // A payload that does not parse is delivered without data (the client reloads by id) instead of stalling the wall's
    // reads on one bad row.
    private static JsonElement? Parse(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
