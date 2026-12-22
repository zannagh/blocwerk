// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>Takes back the latest confirmed wall update. Wall admins only, never on a kiosk tablet.</summary>
public interface IWallUndoService
{
    /// <summary>What an undo would do; null when the wall has no update that can be undone, or only its first one.</summary>
    Task<WallUndoPreview?> PreviewAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Undoes the update. Refused when the wall changed since the preview.</summary>
    Task UndoAsync(Guid wallId, Guid recordId, string version, CancellationToken ct = default);
}
