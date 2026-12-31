// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Which hold of its product's set a new hold is, and how it is mounted.</summary>
public readonly record struct HoldSetPlace(Guid? SetMemberId, HoldMounts? Mount);
