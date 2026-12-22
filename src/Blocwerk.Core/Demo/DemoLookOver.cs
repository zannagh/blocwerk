// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The app admin's look-over choices for one demo (<see cref="DemoLookOverChoice"/>), as a copy applies them: a name
/// the admin renamed comes over under the new name, a photo the admin replaced or left out comes over that way. Anything
/// the admin did not decide comes over as it is, except a photo: one the admin has not looked over yet (a new photo on the
/// source) is left out until they do.
/// </summary>
internal sealed class DemoLookOver
{
    private readonly Dictionary<(DemoLookOverKind Kind, string Original), DemoLookOverChoice> choices;
    private readonly DemoPhotoChoice unseenPhoto;

    private DemoLookOver(IEnumerable<DemoLookOverChoice> rows, DemoPhotoChoice unseen)
    {
        choices = rows.ToDictionary(c => (c.Kind, c.Original));
        unseenPhoto = unseen;
    }

    /// <summary>
    /// No choices: a new demo, which keeps every photo. Nobody reads it before its first look-over, which refreshes it
    /// with the admin's choices.
    /// </summary>
    public static DemoLookOver None { get; } = new([], DemoPhotoChoice.Keep);

    /// <summary>The choices stored for <paramref name="demoWallId"/>.</summary>
    /// <param name="db">A context.</param>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The choices.</returns>
    public static async Task<DemoLookOver> LoadAsync(BlocwerkDbContext db, Guid demoWallId, CancellationToken ct) =>
        new(await db.DemoLookOverChoices.AsNoTracking().Where(c => c.DemoWallId == demoWallId).ToListAsync(ct), DemoPhotoChoice.LeaveOut);

    /// <summary>The name the demo shows for <paramref name="original"/>.</summary>
    /// <param name="kind">What the name is of.</param>
    /// <param name="original">The name on the source wall.</param>
    /// <returns>The admin's rename, or the name as it is.</returns>
    public string Name(DemoLookOverKind kind, string original) =>
        choices.TryGetValue((kind, original), out var c) && !string.IsNullOrWhiteSpace(c.Replacement) ? c.Replacement : original;

    /// <summary>What the demo shows for the source photo hashed <paramref name="sha"/>.</summary>
    /// <param name="kind">The wall's photo or a panel's.</param>
    /// <param name="sha">The source photo's hash, or null for none.</param>
    /// <returns>The admin's choice; for a photo with none, left out (kept on a new demo); for no photo, keep.</returns>
    public DemoPhotoChoice Photo(DemoLookOverKind kind, byte[]? sha) => ContentHash.ToHex(sha) is not { } hex
        ? DemoPhotoChoice.Keep
        : choices.TryGetValue((kind, hex), out var c) ? c.Photo : unseenPhoto;

    /// <summary>
    /// Whether the admin once answered that the source wall's own photo hashed <paramref name="sha"/> must not show. New
    /// demos are not asked any more (the demo shows its centre panel's photo), but a stored answer stays in force.
    /// </summary>
    /// <param name="sha">The source wall's own photo's hash, or null for none.</param>
    /// <returns>True for a stored answer other than keep.</returns>
    public bool WithholdsWallPhoto(byte[]? sha) =>
        ContentHash.ToHex(sha) is { } hex
        && choices.TryGetValue((DemoLookOverKind.WallPhoto, hex), out var c)
        && c.Photo != DemoPhotoChoice.Keep;

    /// <summary>
    /// The hash of the earlier photo the admin was shown and chose for the panel photo hashed <paramref name="sha"/>
    /// (<see cref="DemoPhotoChoice.EarlierPhoto"/>), or null: then the panel shows no photo.
    /// </summary>
    /// <param name="sha">The live panel photo's hash.</param>
    /// <returns>The chosen photo's hash, or null.</returns>
    public byte[]? EarlierPhoto(byte[]? sha) =>
        ContentHash.ToHex(sha) is { } hex
        && choices.TryGetValue((DemoLookOverKind.PanelPhoto, hex), out var c)
        && c is { Photo: DemoPhotoChoice.EarlierPhoto, Replacement: { } chosen }
            ? Convert.FromHexString(chosen)
            : null;
}
