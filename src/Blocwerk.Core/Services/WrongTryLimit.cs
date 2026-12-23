// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// How many wrong passwords or codes in a row an account takes before it has to wait, and the sentences that say so.
/// </summary>
/// <remarks>
/// One rule for every page where a wrong try counts: the sentence always stands there, after the first wrong try as after
/// the tenth, for a name nobody has as for one that waits. No page says that the wait is running, so nobody learns from it
/// whether an account exists.
/// </remarks>
public static class WrongTryLimit
{
    /// <summary>The wrong tries in a row; the last of them starts the wait.</summary>
    public const int Tries = 5;

    private static readonly string[] Words = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];

    /// <summary>How long nothing is compared after that.</summary>
    public static TimeSpan Wait { get; } = TimeSpan.FromMinutes(15);

    /// <summary>For wherever a wrong try counts.</summary>
    public static string Sentence => $"After {Count} wrong tries you have to wait {Minutes} minutes.";

    /// <summary>For the sign-in page after wrong codes: what comes next there is the right password.</summary>
    public static string AfterCodes => $"After {Count} wrong codes you have to wait {Minutes} minutes, even with the right password.";

    /// <summary>For the sign-in page after a new password: it does not end the wait.</summary>
    public static string AfterReset => $"If there were {Count} wrong tries before, you still have to wait {Minutes} minutes.";

    private static string Count => Words[Tries];

    private static int Minutes => (int)Wait.TotalMinutes;
}
