// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The antiforgery pair a visitor link's start needs: send <paramref name="Token"/> in the header <paramref name="Header"/>.</summary>
public sealed record VisitAntiforgery(string Header, string? Token);
