// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// Where the hold detector comes from, said wherever the app hands the model file to another computer. Only for the files
/// the app knows (THIRD-PARTY-NOTICES.md): a server may run a model of its own, whose source the app does not know.
/// </summary>
public static partial class DetectorSource
{
    /// <summary>The licence text and what the model file says about itself.</summary>
    public const string NoticesUrl = "https://github.com/zannagh/blocwerk/blob/main/THIRD-PARTY-NOTICES.md";

    private const string ClimbingCrux = "climbingcrux.onnx";

    // Said wherever the source of Blocwerk's own model is (THIRD-PARTY-NOTICES.md). ASCII only: it is in a header too.
    private const string OldDetectorLabels =
        "Part of the training labels are holds that the earlier detector (climbingcrux.onnx) had found on our own walls " +
        "and that people kept or corrected.";

    private const string OwnLink =
        $"<{NoticesUrl}>; rel=\"license\"; title=\"Start weights LibreYOLO26l-obj365: Apache-2.0. Training photos and labels of climbingcrux: no licence of its own stated for the data. {OldDetectorLabels}\"";

    // Both Link headers: ASCII only, as a header has to be.
    private const string ClimbingCruxLink =
        $"<{NoticesUrl}>; rel=\"license\"; title=\"Repository mkurc1/climbingcrux_model: MIT. Metadata of the model file: Ultralytics, AGPL-3.0\"";

    // The licence of the repository word for word, as THIRD-PARTY-NOTICES.md has it: its notice has to go with every copy.
    private const string ClimbingCruxText =
        $"""
        Hold detector climbingcrux.onnx from https://github.com/mkurc1/climbingcrux_model.
        That repository is under the MIT License, which follows. The model file's own metadata names Ultralytics as the author and
        AGPL-3.0 (https://ultralytics.com/license) as the licence. See also {NoticesUrl}

        MIT License

        Copyright (c) 2024 Michał Kurcewicz

        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.
        """;

    /// <summary>The source of the model at this path, or null for a model the app does not know.</summary>
    public static string? Of(string modelPath) =>
        IsClimbingCrux(modelPath) ? ClimbingCruxText
        : IsOwn(modelPath)
            ? $"{OwnText(Path.GetFileName(modelPath))}\n\n{Resource("LibreYOLO26l-obj365.NOTICE.txt")}\n{Resource("Apache-2.0.txt")}"
        : null;

    /// <summary>The <c>Link</c> header beside a download of the file itself, or null for a model the app does not know.</summary>
    public static string? LicenceLinkOf(string modelPath) =>
        IsClimbingCrux(modelPath) ? ClimbingCruxLink
        : IsOwn(modelPath) ? OwnLink
        : null;

    private static bool IsClimbingCrux(string modelPath) =>
        string.Equals(Path.GetFileName(modelPath), ClimbingCrux, StringComparison.OrdinalIgnoreCase);

    private static bool IsOwn(string modelPath) => OwnName().IsMatch(Path.GetFileName(modelPath));

    // Blocwerk's own model. Only size l: every size's start weights have their own NOTICE, and only l's is here.
    [GeneratedRegex(@"\Ablocwerk-holds-\d{4}-\d{2}-\d{2}-l\.onnx\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnName();

    private static string OwnText(string name) =>
        $"""
        Hold detector {name}, trained for Blocwerk with LibreYOLO 1.10.0
        (MIT, https://github.com/LibreYOLO/libreyolo) from the start weights LibreYOLO26l-obj365
        (Apache-2.0, https://huggingface.co/LibreYOLO/LibreYOLO26l-obj365).
        Training data: the photos and labels of https://github.com/mkurc1/climbingcrux_model, where no licence of its own is
        stated for the data, and Blocwerk's own photos.
        {OldDetectorLabels}
        See also {NoticesUrl}
        The NOTICE file of the start weights and their licence follow.
        """;

    private static string Resource(string name)
    {
        using var stream = typeof(DetectorSource).Assembly.GetManifestResourceStream($"Blocwerk.Core.Recognition.{name}")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
