// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms;

/// <summary>A gym of this name is listed in this place already; the person may go on (<see cref="GymDraft.AddAnyway"/>).</summary>
public sealed class GymTwinException() : UserFacingException(GymService.TwinMessage);
