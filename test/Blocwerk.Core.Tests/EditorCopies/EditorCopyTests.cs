// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The language of the machine does not matter: every step of a copy runs without one. Set here, before the test's own method, so it lasts.</summary>
public abstract class EditorCopyTests
{
    protected EditorCopyTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
}
