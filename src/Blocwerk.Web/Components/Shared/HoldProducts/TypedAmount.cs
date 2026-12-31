// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>
/// An amount of money as somebody typed it. Read only where it means one thing: "1.500" may be a thousand and a half
/// thousand or one and a half, so more than two decimals as typed are refused with that question.
/// </summary>
public static partial class TypedAmount
{
    public static decimal Parse(string typed)
    {
        var text = typed.Trim();
        if (Grouped().IsMatch(text))
        {
            text = Spaces().Replace(text, string.Empty);
        }

        text = text.Replace(',', '.');
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
        {
            throw new UserFacingException($"'{typed}' is not an amount. Write it like 89.00.");
        }

        var dot = text.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0 || text.Length - dot - 1 <= 2)
        {
            return amount;
        }

        var whole = text.Remove(dot, 1);
        var cents = decimal.Round(amount, 2).ToString("0.00", CultureInfo.InvariantCulture);
        throw new UserFacingException(
            $"'{typed}' has more than two decimals: did you mean {whole} or {cents}? Write a thousand without a separator.");
    }

    // A thousand written in groups of three with a space, which no decimal is ever written with.
    [GeneratedRegex(@"^\d{1,3}(\s\d{3})+([.,]\d{1,2})?$")]
    private static partial Regex Grouped();

    [GeneratedRegex(@"\s")]
    private static partial Regex Spaces();
}
