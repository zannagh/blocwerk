// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Allowances;

/// <summary>A waiting request with what an app admin looks at before answering.</summary>
/// <param name="Request">The request, with who asked and how many walls they own.</param>
/// <param name="AccountCreated">When that account was made.</param>
/// <param name="Walls">The walls of their own, by name.</param>
public sealed record WallRequestDetail(WallRequestView Request, DateTimeOffset AccountCreated, IReadOnlyList<WallRequestWall> Walls);
