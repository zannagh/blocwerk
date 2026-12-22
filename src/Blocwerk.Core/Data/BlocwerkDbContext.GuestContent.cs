// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>What the pages for guests of public walls start from.</summary>
public partial class BlocwerkDbContext
{
    /// <summary>Since when guests read the comments of people who do not share their info (one row).</summary>
    public DbSet<GuestContentStart> GuestContentStarts => Set<GuestContentStart>();
}
