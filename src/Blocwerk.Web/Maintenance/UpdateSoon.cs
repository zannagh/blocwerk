// <copyright file="UpdateSoon.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.Maintenance;

/// <summary>A live "Blocwerk is updating soon" notice (<see cref="UpdateSoonNotice"/>).</summary>
/// <param name="NoticedAt">When the deploy first said it is waiting; kept while it keeps saying so.</param>
/// <param name="SaveAt">When open editors save by themselves and stop holding the deploy gate.</param>
/// <param name="ExpiresAt">When the notice drops unless the deploy says it is still waiting.</param>
public sealed record UpdateSoon(DateTimeOffset NoticedAt, DateTimeOffset SaveAt, DateTimeOffset ExpiresAt)
{
    /// <summary>Whole seconds until <see cref="SaveAt"/>, never negative.</summary>
    public int SaveInSeconds(DateTimeOffset now) => Math.Max(0, (int)Math.Ceiling((SaveAt - now).TotalSeconds));
}
