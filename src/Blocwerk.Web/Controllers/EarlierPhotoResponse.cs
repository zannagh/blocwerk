// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.EarlierPhotos;

namespace Blocwerk.Web.Controllers;

/// <summary>A wall photo that is not today's, for the companion app.</summary>
/// <param name="Kind"><c>panel</c> or <c>reset</c>: together with <paramref name="Id"/> it names the photo.</param>
/// <param name="Id">The id within its kind.</param>
/// <param name="Position">Where on the wall it is, in words.</param>
/// <param name="ReplacedBy">The version that replaced it; the list groups by this.</param>
/// <param name="Until">When the wall stopped showing it.</param>
/// <param name="Sha">The hash its picture is read by; of the grey picture once it is removed.</param>
/// <param name="RemovedAt">When it was removed; null while it is still there.</param>
/// <param name="RemovedBy">The name of who removed it.</param>
/// <param name="IsTodays">Whether the same picture is on the wall today, so that it cannot be removed.</param>
/// <param name="EndsUndoOf">Until when the last update can be undone, when removing this photo ends that; else null.</param>
public sealed record EarlierPhotoResponse(
    string Kind,
    Guid Id,
    string Position,
    int ReplacedBy,
    DateTimeOffset Until,
    string? Sha,
    DateTimeOffset? RemovedAt,
    string? RemovedBy,
    bool IsTodays,
    DateTimeOffset? EndsUndoOf)
{
    private const string Panel = "panel";
    private const string Reset = "reset";

    /// <summary>The kind a route names, or null for a word that is none.</summary>
    internal static EarlierPhotoKind? KindOf(string kind) => kind switch
    {
        Panel => EarlierPhotoKind.Panel,
        Reset => EarlierPhotoKind.Reset,
        _ => null,
    };

    /// <summary>The photo as the app reads it.</summary>
    internal static EarlierPhotoResponse Of(EarlierPhoto photo) => new(
        photo.Kind == EarlierPhotoKind.Panel ? Panel : Reset,
        photo.Id,
        photo.Position,
        photo.ReplacedBy,
        photo.Until,
        photo.Sha,
        photo.RemovedAt,
        photo.RemovedBy,
        photo.IsTodays,
        photo.EndsUndoOf);
}
