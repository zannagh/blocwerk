// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

public enum TrainingAreaKind
{
    /// <summary>A volume: a large shape holds are screwed onto. Labelled as its own class.</summary>
    Volume = 0,

    /// <summary>Pixels to leave out of training (a person, a mat, another wall): painted grey in the bundle image.</summary>
    Ignore = 1,

    /// <summary>The owner checked every hold in here: a spot without a hold really has none.</summary>
    Checked = 2,
}
