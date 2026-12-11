// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The instance's demo wall, for reading it without an account (<c>GET /api/v1/demo</c>).</summary>
/// <param name="WallId">The demo wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="ReadToken">
/// Its share token: send it as <c>?token=</c> on the wall's document, asset, manifest and feed routes, with no
/// credential. Read it again rather than keeping it forever: the server can replace it.
/// </param>
/// <param name="UpdatedAt">When the wall last changed, as far as the server's feed knows; else when it was made.</param>
public sealed record DemoWallResponse(Guid WallId, string Name, string ReadToken, DateTimeOffset UpdatedAt);
