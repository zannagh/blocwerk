// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// Who the session (HTTP request or circuit) acts as, once resolved. Filled by the current-user service and attached to
/// every context of the session, so the guest guard knows the writer even where a service does not stamp
/// <see cref="Data.BlocwerkDbContext.CurrentUserId"/>. Scoped.
/// </summary>
public sealed class ActingUser
{
    /// <summary>The signed-in user's id, or null while nobody has been resolved.</summary>
    public Guid? Id { get; set; }
}
