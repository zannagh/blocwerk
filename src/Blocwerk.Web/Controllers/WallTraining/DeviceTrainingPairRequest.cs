// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of a training merge and its preview: the wall tools' two holds, and the draft's stamp for the merge.</summary>
/// <param name="FirstId">The first hold; for the merge, the one that stays.</param>
/// <param name="SecondId">The second hold; for the merge, the one merged into the first.</param>
/// <param name="Stamp">The draft's stamp when the app read it; not needed for a preview.</param>
public sealed record DeviceTrainingPairRequest(Guid? FirstId, Guid? SecondId, int? Stamp);
