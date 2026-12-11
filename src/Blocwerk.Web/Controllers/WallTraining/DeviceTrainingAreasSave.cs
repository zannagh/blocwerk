// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>PUT …/projects/{id}/areas</c>: every area, and the whole-image statement, against a stamp.</summary>
/// <param name="Stamp">The draft's stamp when the app read it.</param>
/// <param name="Areas">The areas as they should be (replaces them).</param>
/// <param name="WholeImageChecked">Every hold outside the ignore areas is labelled.</param>
public sealed record DeviceTrainingAreasSave(int? Stamp, IReadOnlyList<DeviceTrainingArea>? Areas, bool WholeImageChecked);
