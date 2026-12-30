// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>A wall editor without a page around it, saving to the harness's database.</summary>
internal static class StaleEditor
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>An editor on <paramref name="holds"/> that saves through <paramref name="walls"/>.</summary>
    public static WallPhotoEditor Open(IWallService walls, List<Hold> holds)
    {
        var saver = () => new HoldBatchSaver(walls, _ => throw new InvalidOperationException(), NullLogger.Instance);

        // Set directly because there is no renderer here to pass parameters (BL0005 is about real renders).
#pragma warning disable BL0005
        return new WallPhotoEditor
        {
            Holds = holds,
            OnBatchSave = new EventCallback<WallPhotoEditor.BatchChanges>(
                null, (Func<WallPhotoEditor.BatchChanges, Task>)(c => saver().SaveAsync(c))),
        };
#pragma warning restore BL0005
    }

    public static void Call(WallPhotoEditor editor, string method, params object?[] args) =>
        typeof(WallPhotoEditor).GetMethod(method, Private)!.Invoke(editor, args);

    /// <summary>Picks a hold, as a tap on it does with Move or Pull.</summary>
    public static void Pick(WallPhotoEditor editor, Hold hold)
    {
        typeof(WallPhotoEditor).GetProperty("_selectedHoldId", Private)!.SetValue(editor, hold.Id);
        typeof(WallPhotoEditor).GetField("pullHoldId", Private)!.SetValue(editor, hold.Id);
    }

    /// <summary>"Mark as changed", to be saved with the batch.</summary>
    public static void Mark(WallPhotoEditor editor, Hold hold) =>
        ((HashSet<Guid>)typeof(WallPhotoEditor).GetField("_markChangedHoldIds", Private)!.GetValue(editor)!).Add(hold.Id);

    /// <summary>Saves; without <paramref name="marksToo"/> as before a deploy, which leaves marks and deletions pending.</summary>
    public static Task Save(WallPhotoEditor editor, bool marksToo = true) =>
        (Task<bool>)typeof(WallPhotoEditor).GetMethod("SaveBatchAsync", Private)!.Invoke(editor, [marksToo])!;

    public static async Task<Hold> StoredAsync(WallTestHarness harness, Guid id)
    {
        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        return await db.Holds.AsNoTracking().SingleAsync(h => h.Id == id);
    }
}
