// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.LookOver;

namespace Blocwerk.Web.Controllers;

/// <summary>A group action's answer: how many of the listed findings it settled (of how many asked), and the state after.</summary>
public sealed record LookOverBulkAnswered(LookOverBulkResult Result, WallLookOverState State);
