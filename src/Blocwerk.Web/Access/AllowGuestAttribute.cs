// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Access;

/// <summary>
/// A write method a read-only guest may call: leaving the wall, or a POST that only reads. The data-layer guard
/// (<c>GuestWriteInterceptor</c>) still applies to whatever it saves.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowGuestAttribute : Attribute
{
    public AllowGuestAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>Why a guest may call it.</summary>
    public string Reason { get; }
}
