// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>Barring people from taking part in a gym's sections, for the gym's admins alone, and never from a kiosk tablet.</summary>
public interface IGymBarService
{
    /// <summary>Who is barred, the latest first.</summary>
    Task<IReadOnlyList<GymBarView>> ListAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Bars somebody who wrote something in the gym's sections and does not help run the gym. Barring twice changes nothing.</summary>
    Task BarAsync(Guid gymId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Takes down everything somebody barred added to the gym's sections: comments, ratings, grade votes and beta videos are deleted, the
    /// boulders they added are archived, as others logged there. Their own logs stay theirs. Can be repeated.
    /// </summary>
    /// <returns>How many of them went, all kinds together.</returns>
    Task<int> TakeDownAsync(Guid gymId, Guid userId, CancellationToken ct = default);

    /// <summary>Lifts a bar; nothing happens when there is none.</summary>
    Task LiftAsync(Guid gymId, Guid userId, CancellationToken ct = default);
}
