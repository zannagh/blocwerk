// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Core.Gyms;

/// <summary>The names of one page, waiting for it to go live.</summary>
internal sealed record SectionNameHeld(Guid ReaderId, Guid BoulderId, GuestVisit Visit, DateTimeOffset Until);
