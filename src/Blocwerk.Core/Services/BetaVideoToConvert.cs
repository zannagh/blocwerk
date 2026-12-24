// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What the normalizer needs to know about a clip before it converts it.</summary>
/// <param name="Stored">What the row says about the file.</param>
/// <param name="BoulderId">The boulder it is on.</param>
/// <param name="UploaderId">Who uploaded it.</param>
/// <param name="IsNew">Whether it was never converted before, so that nobody was told of it yet.</param>
internal sealed record BetaVideoToConvert(BetaVideoStored Stored, Guid BoulderId, Guid UploaderId, bool IsNew);
