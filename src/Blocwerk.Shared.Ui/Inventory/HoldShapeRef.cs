// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>A 3D shape to open in the viewer.</summary>
/// <param name="Title">The product, and the hold of its set.</param>
/// <param name="Url">Where the binary glTF is read.</param>
public sealed record HoldShapeRef(string Title, string Url);
