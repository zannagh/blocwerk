// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>The <c>wall</c> document: what a wall view draws before any hold or boulder.</summary>
/// <param name="V">The schema version (<see cref="DataDocumentSchema.Version"/>).</param>
/// <param name="WallId">The wall.</param>
/// <param name="Name">The wall's name.</param>
/// <param name="Description">The wall's description, if any.</param>
/// <param name="Angle">The wall's overall angle in degrees.</param>
/// <param name="Generation">The wall's live generation.</param>
/// <param name="PhotoSha">The single-image wall photo's sha (the fallback of the origin panel), or null.</param>
/// <param name="Border">The wall's border outline, or null.</param>
/// <param name="Segments">The segments, by sort order then id.</param>
/// <param name="Panels">The live panels (the newest with a photo per cell), by row then column.</param>
/// <param name="UnderMaintenance">True while the wall is in update mode (absent from an older server's document).</param>
/// <param name="MaintenanceByUserId">The admin who turned update mode on, or null while it is off.</param>
/// <param name="InBetweenGrades">True when the wall's boulders can have a grade between two neighbours, such as "6B+/6C".</param>
/// <remarks>
/// <see cref="UnderMaintenance"/> is the wall's update mode and <see cref="MaintenanceByUserId"/> the admin who turned it on
/// (null while update mode is off). A reader shows the wall only when it is that admin; everyone else gets "This wall is
/// currently being updated", as on the web. It is the one user id a data document carries, and only while update mode is
/// on: the document is shared by a whole class, so it cannot say "you" itself.
/// </remarks>
public sealed record WallDocument(
    int V,
    Guid WallId,
    string Name,
    string? Description,
    int Angle,
    int Generation,
    string? PhotoSha,
    IReadOnlyList<DocumentPoint>? Border,
    IReadOnlyList<WallDocumentSegment> Segments,
    IReadOnlyList<WallDocumentPanel> Panels,
    bool UnderMaintenance = false,
    Guid? MaintenanceByUserId = null,
    bool InBetweenGrades = false);
