// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Public;

/// <summary>What guests are not shown while a report about it is open. Members see it as before until an admin decides.</summary>
public static class GuestReports
{
    /// <summary>The reported things of one kind that nobody has decided about yet.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="kind">A comment, a clip or a boulder.</param>
    /// <returns>Their ids, as a query.</returns>
    public static IQueryable<Guid> Open(BlocwerkDbContext db, ReportTargetKind kind) =>
        db.ContentReports.Where(r => r.TargetKind == kind && r.Status == ReportStatus.Open).Select(r => r.TargetId);
}
