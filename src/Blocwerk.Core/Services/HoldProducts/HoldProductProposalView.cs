// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A change the creator proposed to an approved product, as its creator and app admins see it.</summary>
/// <param name="Approval">Waiting for an app admin, or rejected.</param>
/// <param name="Name">The proposed name (null once rejected).</param>
/// <param name="BuyUrl">The proposed buy link.</param>
/// <param name="ImageSha">The proposed picture's hash, or null for none.</param>
public sealed record HoldProductProposalView(HoldApproval Approval, string? Name, string? BuyUrl, string? ImageSha);
