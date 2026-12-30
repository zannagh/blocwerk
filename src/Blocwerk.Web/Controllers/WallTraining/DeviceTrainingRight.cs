// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>PUT …/projects/{id}/holds/{holdId}/right</c>: a hold needs no change, or that is taken back.</summary>
/// <param name="Stamp">The draft's stamp when the app read it.</param>
/// <param name="Right">True: the hold is right as it is and counts as checked. False: not sure after all.</param>
public sealed record DeviceTrainingRight(int? Stamp, bool? Right);
