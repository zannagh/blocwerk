// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.State;

/// <summary>A kept re-detect plan: whose it is, the plan, and when it is forgotten.</summary>
public sealed record RedetectPlanEntry(Guid UserId, PanelRedetectPlan Plan, DateTimeOffset ExpiresAt);
