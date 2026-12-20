// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>
/// A preview's install as <see cref="GpuJobQueue.ClaimPreviewInstallAsync"/> claimed it, with what the job said before:
/// enough to finish the claim once the model's view is replaced, or to give it back when the view could not be stored.
/// </summary>
/// <param name="JobId">The GPU job.</param>
/// <param name="Step">The claimed preview's step.</param>
/// <param name="Path">The claimed preview's uploaded file.</param>
/// <param name="PreviousStep">The step of the preview installed before, or null.</param>
/// <param name="PreviousPath">That preview's uploaded file, or null.</param>
public sealed record PreviewInstallClaim(Guid JobId, int Step, string Path, int? PreviousStep, string? PreviousPath);
