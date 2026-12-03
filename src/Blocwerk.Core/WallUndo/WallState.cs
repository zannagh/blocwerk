// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;

namespace Blocwerk.Core.WallUndo;

/// <summary>A wall at one moment, as far as an undo has to compare it.</summary>
/// <param name="Boulders">The boulders.</param>
/// <param name="Links">The hold links.</param>
/// <param name="Panels">The panels the update brought live (empty before it).</param>
/// <param name="Prints">A fingerprint of what people edit on a hold, per hold of those panels.</param>
/// <param name="LinksFinalized">Whether the hold links were declared done.</param>
public sealed record WallState(
    IReadOnlyList<BoulderState> Boulders,
    IReadOnlyList<LinkState> Links,
    IReadOnlyList<Guid> Panels,
    IReadOnlyDictionary<Guid, string> Prints,
    bool LinksFinalized)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    public static WallState FromJson(string json) =>
        JsonSerializer.Deserialize<WallState>(json) ?? throw new InvalidOperationException("The update record cannot be read.");
}
