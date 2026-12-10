// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A hold manufacturer, with how many current products it has.</summary>
/// <param name="Id">The manufacturer.</param>
/// <param name="Name">Its name.</param>
/// <param name="ProductCount">Its current (unmerged) products.</param>
public sealed record HoldManufacturerView(Guid Id, string Name, int ProductCount);
