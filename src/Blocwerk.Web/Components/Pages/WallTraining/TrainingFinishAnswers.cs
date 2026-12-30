// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <summary>What the owner answered on the Finish sheet.</summary>
/// <param name="EveryHold">Every hold in the photo has an outline: the whole photo counts, not only the checked holds.</param>
/// <param name="Rights">Where the photo is from, with the statement accepted by sending.</param>
public sealed record TrainingFinishAnswers(bool EveryHold, TrainingRights Rights);
