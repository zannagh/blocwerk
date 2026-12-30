// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>POST /api/v1/me/wall-training/notice</c>: the user read the notice.</summary>
/// <param name="Version">The version of the text they were shown.</param>
public sealed record DeviceTrainingNoticeRead(int Version);
