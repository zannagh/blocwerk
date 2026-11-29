// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Access;

/// <summary>
/// Marks every loaded user row that is hidden from its context's viewer (<see cref="User.IsHiddenFromViewer"/>). A
/// boulder's creator arrives as such a row, which the query filter cannot leave out without losing the boulder.
/// </summary>
public sealed class HiddenUserMarker : IMaterializationInterceptor
{
    public static HiddenUserMarker Instance { get; } = new();

    public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
    {
        if (entity is User user && materializationData.Context is BlocwerkDbContext db)
        {
            user.IsHiddenFromViewer = db.IsHiddenFromViewer(user);
        }

        return entity;
    }
}
