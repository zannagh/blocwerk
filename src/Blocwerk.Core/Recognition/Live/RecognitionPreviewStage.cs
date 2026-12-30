// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Live;

/// <summary>What the recognition of one photo is doing, for whoever watches it.</summary>
public enum RecognitionPreviewStage
{
    /// <summary>The holds are being searched; there is nothing to show yet.</summary>
    Detecting = 0,

    /// <summary>Every hold has its box; the outlines arrive in parts.</summary>
    Outlining = 1,

    /// <summary>All outlines are there and the result is being stored.</summary>
    Saving = 2,

    /// <summary>Stored: read the wall or the training photo itself from now on.</summary>
    Done = 3,

    /// <summary>It ended without a result; the preview is empty.</summary>
    Failed = 4,

    /// <summary>The holds are stored; which way each is pulled is being suggested.</summary>
    Directing = 5,
}
