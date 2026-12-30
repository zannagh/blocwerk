// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>The switch "Use this wall's photos to improve hold detection". Only the wall's owner sees and changes it.</summary>
public interface ITrainingWallConsentService
{
    /// <summary>The switch; null for anybody who is not to see it (not the owner, a tablet, no access to Wall Training).</summary>
    Task<TrainingWallConsentState?> GetAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Records the owner's agreement to the text of <paramref name="textVersion"/>. Makes no photo.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="textVersion">The text the owner was shown; refused when it is no longer the current one.</param>
    /// <param name="ct">Cancels the request.</param>
    Task SwitchOnAsync(Guid wallId, int textVersion, CancellationToken ct = default);

    /// <summary>
    /// Ends the agreement and takes back every training photo made from the wall, in one transaction. Returns how many.
    /// </summary>
    Task<int> SwitchOffAsync(Guid wallId, CancellationToken ct = default);
}
