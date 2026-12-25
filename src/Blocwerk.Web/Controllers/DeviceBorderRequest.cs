// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of saving the wall's border.</summary>
public sealed class DeviceBorderRequest
{
    /// <summary>The corners, 0..1 of the photo; empty removes the border.</summary>
    public List<ShapePoint?>? Points { get; set; }
}
