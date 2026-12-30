// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>One entry of a gym's log, for the app admins.</summary>
/// <param name="Id">The entry.</param>
/// <param name="At">When it was.</param>
/// <param name="Type">What was done.</param>
/// <param name="Who">Who did it; null when that account was deleted, or when nobody did (a gym left without anybody is hidden by itself).</param>
/// <param name="Whom">Whom it is about; null when it is about nobody, or their account was deleted.</param>
/// <param name="Former">On a handover, who ran the gym before; null when their account was deleted.</param>
/// <param name="Details">What the entry keeps beside that: a role, or a section's name.</param>
/// <param name="ByPlan">A reset the gym's setting plan did, so nobody is named.</param>
public sealed record GymLogView(Guid Id, DateTimeOffset At, GymLogType Type, string? Who, string? Whom, string? Former, string? Details, bool ByPlan = false);
