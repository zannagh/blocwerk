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
        : SizeOfOwn(modelPath) is { } size ? $"{OwnText(Path.GetFileName(modelPath), size)}\n\n{ApacheTerms()}"
        : null;

    /// <summary>The <c>Link</c> header beside a download of the file itself, or null for a model the app does not know.</summary>
    public static string? LicenceLinkOf(string modelPath) =>
        IsClimbingCrux(modelPath) ? ClimbingCruxLink
        : SizeOfOwn(modelPath) is { } size
            ? $"<{NoticesUrl}>; rel=\"license\"; title=\"Start weights LibreYOLO26{size}-obj365: Apache-2.0. Training photos of climbingcrux: no licence stated\""
        : null;

    private static bool IsClimbingCrux(string modelPath) =>
        string.Equals(Path.GetFileName(modelPath), ClimbingCrux, StringComparison.OrdinalIgnoreCase);

    // Blocwerk's own models, blocwerk-holds-<date>-<size>.onnx: the size says which start weights.
    private static string? SizeOfOwn(string modelPath) =>
        OwnName().Match(Path.GetFileName(modelPath)) is { Success: true } match ? match.Groups["size"].Value.ToLowerInvariant() : null;

    [GeneratedRegex(@"\Ablocwerk-holds-\d{4}-\d{2}-\d{2}-(?<size>[sml])\.onnx\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnName();

    private static string OwnText(string name, string size) =>
        $"""
        Hold detector {name}, trained for Blocwerk with LibreYOLO 1.10.0
        (MIT, https://github.com/LibreYOLO/libreyolo) from the start weights LibreYOLO26{size}-obj365
        (Apache-2.0, https://huggingface.co/LibreYOLO/LibreYOLO26{size}-obj365).
        Training data: the photos of https://github.com/mkurc1/climbingcrux_model, for which no licence is stated, and
        Blocwerk's own photos. See also {NoticesUrl}
        The licence of the start weights follows.
        """;

    private static string ApacheTerms()
    {
        using var stream = typeof(DetectorSource).Assembly.GetManifestResourceStream("Blocwerk.Core.Recognition.Apache-2.0.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
