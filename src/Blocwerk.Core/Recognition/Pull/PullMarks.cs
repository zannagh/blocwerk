// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>
/// From which certainty on a suggested direction is shown, and how. Read off the model's own test on one wall: of those from
/// <see cref="Plain"/> on, 97 of 100 were less than 45 degrees off; between the marks one in four was further off.
/// </summary>
public static class PullMarks
{
    /// <summary>From here on it is shown as a plain suggestion.</summary>
    public const double Plain = 6;

    /// <summary>From here on, below <see cref="Plain"/>, it is shown as unsure; below, only that none was found.</summary>
    public const double Unsure = 3;
}
