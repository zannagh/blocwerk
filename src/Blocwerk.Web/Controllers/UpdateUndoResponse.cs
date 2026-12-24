// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the wall's last update can be undone. Both null: there is nothing to undo.</summary>
/// <param name="Offer">What the undo would do.</param>
/// <param name="Blocked">Why it is not possible, in a sentence.</param>
public sealed record UpdateUndoResponse(UpdateUndoOffer? Offer, string? Blocked);
