// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.SecondFactor;

/// <summary>
/// What a recovery code looks like: 16 characters without 0, O, 1, I and L, printed in groups of four. That is 79 random
/// bits, so a fast hash is enough: nobody finds a code from its hash.
/// </summary>
public static class RecoveryCodeFormat
{
    /// <summary>How many codes an account gets at once.</summary>
    public const int Count = 10;

    /// <summary>The characters of a code, without the dashes.</summary>
    public const int Length = 16;

    /// <summary>The characters a code is made of.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    /// <summary>What somebody reads who typed something that cannot be a recovery code.</summary>
    public const string Sentence = "A recovery code has 16 characters. 0, O, 1, I and L never appear in it.";

    private const int GroupLength = 4;
    private const int AuthenticatorDigits = 6;

    /// <summary>A new code as it is printed.</summary>
    /// <returns>The code, in groups.</returns>
    public static string New()
    {
        string code;
        do
        {
            code = RandomNumberGenerator.GetString(Alphabet, Length);
        }
        while (IsMistakenForAuthenticator(code));

        return string.Join('-', code.Chunk(GroupLength).Select(group => new string(group)));
    }

    /// <summary>
    /// True for a code with exactly six digits. The app's older versions drop everything but digits from what is pasted, and
    /// would send those six as an authenticator's code: a wrong try. Such a code is never given out.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>Whether it is drawn again.</returns>
    public static bool IsMistakenForAuthenticator(string code) => code.Count(char.IsAsciiDigit) == AuthenticatorDigits;

    /// <summary>The six digits of an authenticator's code, without spaces; null for anything else.</summary>
    /// <param name="typed">The text from the field.</param>
    /// <returns>The digits, or null.</returns>
    public static string? ReadAuthenticator(string? typed)
    {
        if (typed is null || typed.Length > 4 * AuthenticatorDigits)
        {
            return null;
        }

        var digits = string.Concat(typed.Where(c => !char.IsWhiteSpace(c)));
        return digits.Length == AuthenticatorDigits && digits.All(char.IsAsciiDigit) ? digits : null;
    }

    /// <summary>What was typed, without spaces and dashes and in capitals; null when it cannot be a recovery code.</summary>
    /// <param name="typed">The text from the field.</param>
    /// <returns>The code's 16 characters, or null.</returns>
    public static string? Read(string? typed)
    {
        // Long enough for any way of writing it; nobody makes the server walk through megabytes.
        if (typed is null || typed.Length > 4 * Length)
        {
            return null;
        }

        var code = new string(typed.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray()).ToUpperInvariant();
        return code.Length == Length && code.All(c => Alphabet.Contains(c)) ? code : null;
    }

    /// <summary>What is stored of a code: a hash that also names the account, so equal codes of two people differ.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="code">The code as <see cref="Read"/> gives it.</param>
    /// <returns>Lower-case hex.</returns>
    public static string Hash(Guid userId, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes($"{userId:N}:{code}")));
}
