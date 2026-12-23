// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>The change history's copies.</summary>
internal sealed partial class WallPhotoEraser
{
    private async Task BlankHistoryCopyAsync(string key, IReadOnlySet<string> keep)
    {
        if (await db.JournalBlobs.Where(b => b.Sha256 == key).Select(b => b.Bytes).FirstOrDefaultAsync(ct) is not { Length: > 0 } bytes)
        {
            return;
        }

        var sha = ContentHash.ToHex(ContentHash.Of(bytes))!;
        if (keep.Contains(sha))
        {
            return;
        }

        Removed.Add(sha);
        if (!await others.NeedAsync(key, bytes))
        {
            await ReplaceHistoryCopyAsync(key, Grey(sha, bytes));
        }
    }

    /// <summary>
    /// Points the entries at the grey picture under its own key. The photo's key must not stay with other bytes: the history
    /// stores no key twice, so the same photo, uploaded again later and cropped, would come back grey with "Undo crop".
    /// </summary>
    private async Task ReplaceHistoryCopyAsync(string key, byte[] grey)
    {
        var greyKey = ContentHash.ToHex(ContentHash.Of(grey))!;
        if (key == greyKey)
        {
            return; // Grey already, from an earlier removal.
        }

        var entries = await db.ChangeJournalEntries
            .Where(e => (e.BeforeJson != null && e.BeforeJson.Contains(key)) || (e.AfterJson != null && e.AfterJson.Contains(key)))
            .ExecuteUpdateAsync(
                s => s.SetProperty(e => e.BeforeJson, e => e.BeforeJson!.Replace(key, greyKey))
                    .SetProperty(e => e.AfterJson, e => e.AfterJson!.Replace(key, greyKey)),
                ct);
        await db.JournalBlobs.Where(b => b.Sha256 == key).ExecuteDeleteAsync(ct);
        if (entries > 0 && await db.JournalBlobs.FindAsync([greyKey], ct) is null)
        {
            db.JournalBlobs.Add(new JournalBlob { Sha256 = greyKey, Bytes = grey, Len = grey.LongLength });
        }
    }
}
