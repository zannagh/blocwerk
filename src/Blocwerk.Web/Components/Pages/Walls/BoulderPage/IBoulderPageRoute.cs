// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <summary>What the boulder page shows right now. Read live at each use: a load that is still running sees the next route.</summary>
internal interface IBoulderPageRoute
{
    Guid WallId { get; }

    Guid BoulderId { get; }

    string? ShareToken { get; }

    Boulder? Boulder { get; }

    /// <summary>Gets what a public wall's guest was given; null until it is read, and for everybody else.</summary>
    PublicGuestPage? Guest { get; }

    bool IsPublicGuest { get; }
}
