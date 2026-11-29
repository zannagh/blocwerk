// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Visits;

/// <summary>The member already holds <see cref="View3DSessionStore.MaxLiveSessions"/> live 3D view sessions.</summary>
public sealed class View3DSessionLimitException : Exception
{
    public View3DSessionLimitException()
        : base("Too many open 3D views. Close one or try again later.")
    {
    }
}
