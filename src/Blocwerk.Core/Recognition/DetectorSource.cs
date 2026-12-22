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

    /// <summary>The <c>Link</c> header beside a download of the file itself. ASCII only, as a header has to be.</summary>
    public const string LicenceLink =
        $"<{NoticesUrl}>; rel=\"license\"; title=\"Repository mkurc1/climbingcrux_model: MIT. Metadata of the model file: Ultralytics, AGPL-3.0\"";

    private const string ModelName = "climbingcrux.onnx";

    // The licence of the repository word for word, as THIRD-PARTY-NOTICES.md has it: its notice has to go with every copy.
    private const string Text =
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
        string.Equals(Path.GetFileName(modelPath), ModelName, StringComparison.OrdinalIgnoreCase) ? Text : null;
}
