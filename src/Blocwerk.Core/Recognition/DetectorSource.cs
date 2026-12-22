// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition;

/// <summary>
/// Where the hold detector comes from, said wherever the app hands the model file to another computer. Only for the file
/// the app is set up with (THIRD-PARTY-NOTICES.md): a server may run a model of its own, whose source the app does not know.
/// </summary>
public static class DetectorSource
{
    /// <summary>The licence text and what the model file says about itself.</summary>
    public const string NoticesUrl = "https://github.com/zannagh/blocwerk/blob/main/THIRD-PARTY-NOTICES.md";

    private const string ModelName = "climbingcrux.onnx";

    private const string Text =
        "Hold detector climbingcrux.onnx from https://github.com/mkurc1/climbingcrux_model, "
        + "Copyright (c) 2024 Micha\u0142 Kurcewicz; that repository is under the MIT License. The model file's own metadata names "
        + "Ultralytics as the author and AGPL-3.0 as the licence. Details and licence text: " + NoticesUrl;

    /// <summary>The source of the model at this path, or null for a model the app does not know.</summary>
    public static string? Of(string modelPath) =>
        string.Equals(Path.GetFileName(modelPath), ModelName, StringComparison.OrdinalIgnoreCase) ? Text : null;
}
