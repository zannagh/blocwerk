// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The real big update; the server stops at the promote, before it or right after it was committed.</summary>
internal sealed class StoppingBigUpdate(IWallBigUpdateService inner, CancellationTokenSource stop, bool afterThePromote) : IWallBigUpdateService
{
    public Task<BigUpdateSession> StageAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> photos, bool takeOverExisting = false, bool fullRevision = false) =>
        inner.StageAsync(wallId, photos, takeOverExisting, fullRevision);

    public Task<BigUpdateSession> StageScanAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> panels, Guid modelId) =>
        inner.StageScanAsync(wallId, panels, modelId);

    public Task<BigUpdateSession> GetStagedAsync(Guid wallId) => inner.GetStagedAsync(wallId);

    public Task<BigUpdateSession> ResumeAsync(Guid wallId, bool use3DEvidence = false) => inner.ResumeAsync(wallId, use3DEvidence);

    public async Task PromoteAsync(Guid wallId, BigUpdateConfirmation confirmation, Guid? expectedSessionId = null, bool onlyFirstSetup = false)
    {
        if (afterThePromote)
        {
            await inner.PromoteAsync(wallId, confirmation, expectedSessionId, onlyFirstSetup);
        }

        await stop.CancelAsync();
        stop.Token.ThrowIfCancellationRequested();
    }

    public Task<HoldMovePlan> PreviewHoldMovesAsync(Guid wallId, BigUpdateConfirmation confirmation) => inner.PreviewHoldMovesAsync(wallId, confirmation);

    public Task DiscardAsync(Guid wallId, Guid? expectedSessionId = null) => inner.DiscardAsync(wallId, expectedSessionId);
}
