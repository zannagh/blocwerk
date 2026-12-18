// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Data;

/// <summary>The stamps that keep an anonymous reader to public walls and an anonymous request from writing.</summary>
public partial class BlocwerkDbContext
{
    /// <summary>
    /// True on a context made for a reader of public walls (<c>PublicOnlyDbContextFactory</c>). The wall query filter then
    /// answers public walls only, as the kiosk stamp answers one wall only, and <see cref="CurrentUserId"/> cannot open it.
    /// Like <see cref="KioskWallId"/> it covers <see cref="Walls"/> and what is reached through it, not sets that have no
    /// filter of their own.
    /// </summary>
    public bool PublicOnly { get; set; }

    /// <summary>
    /// True on a public-only context made while the instance switch for public walls is off
    /// (<c>PublicOnlyDbContextFactory</c>): the sets a public-only context could read answer nothing too, so a wall whose flag is set reads as a private
    /// wall and a read that skipped the grant still shows nothing.
    /// </summary>
    public bool PublicClosed { get; set; }

    /// <summary>
    /// True on a context made in an anonymous web request (<c>AnonymousRequestMark</c>). <c>GuestWriteInterceptor</c>
    /// refuses every save on it. Bulk statements bypass the interceptor and keep their own checks.
    /// </summary>
    public bool AnonymousRequest
    {
        get => anonymousRequest || RequestMark?.IsMarked == true;
        set => anonymousRequest = value;
    }

    /// <summary>
    /// The request's mark, read live: a scoped context made before the pipeline marked the request is refused saves from
    /// the moment it is marked, not only when it is made after.
    /// </summary>
    public Access.AnonymousRequestMark? RequestMark { get; set; }

    private bool anonymousRequest;
}
