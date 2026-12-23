// <copyright file="HookedBigUpdate.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>The real big update, with a hook that runs before each resume (to fail it, or to act as the user meanwhile).</summary>
internal sealed class HookedBigUpdate(IWallBigUpdateService inner, Func<Task> beforeResume) : IWallBigUpdateService
{
    public Task<BigUpdateSession> StageAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> photos, bool takeOverExisting = false, bool fullRevision = false) =>
        inner.StageAsync(wallId, photos, takeOverExisting, fullRevision);

    public Task<BigUpdateSession> StageScanAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> panels, Guid modelId) =>
        inner.StageScanAsync(wallId, panels, modelId);

    public Task<BigUpdateSession> GetStagedAsync(Guid wallId) => inner.GetStagedAsync(wallId);

    public async Task<BigUpdateSession> ResumeAsync(Guid wallId, bool use3DEvidence = false)
    {
        await beforeResume();
        return await inner.ResumeAsync(wallId, use3DEvidence);
    }

    public Task PromoteAsync(Guid wallId, BigUpdateConfirmation confirmation, Guid? expectedSessionId = null, bool onlyFirstSetup = false) =>
        inner.PromoteAsync(wallId, confirmation, expectedSessionId, onlyFirstSetup);

    public Task<Blocwerk.Core.HoldMoves.HoldMovePlan> PreviewHoldMovesAsync(Guid wallId, BigUpdateConfirmation confirmation) =>
        inner.PreviewHoldMovesAsync(wallId, confirmation);

    public Task DiscardAsync(Guid wallId, Guid? expectedSessionId = null) => inner.DiscardAsync(wallId, expectedSessionId);
}
