// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>One thing two products say differently: what stays and what goes, unless the admin picks the other.</summary>
public sealed record ProductMergeDifference(WallProductFields Field, string Label, string Stays, string Goes);
