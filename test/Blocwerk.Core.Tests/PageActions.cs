// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Runs one of a page's or card's own actions without rendering it, and reads the text it then shows.</summary>
internal static class PageActions
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly string[] TextFields = ["error", "errors", "totpError", "avatarError", "correctionMessage", "failure", "message"];

    /// <summary>The text <paramref name="page"/> shows after <paramref name="method"/>, with <paramref name="services"/> injected.</summary>
    public static async Task<string?> ShownAfterAsync(object page, string method, object[] services, params object[] arguments)
    {
        await RunAsync(page, method, services, arguments);
        var shown = TextFields.Select(n => page.GetType().GetField(n, Hidden)).First(f => f is not null)!.GetValue(page);
        return shown is IEnumerable<string> lines ? string.Join('\n', lines) : (string?)shown;
    }

    /// <summary>Runs <paramref name="method"/> of <paramref name="page"/>, with <paramref name="services"/> injected.</summary>
    public static async Task RunAsync(object page, string method, object[] services, params object[] arguments)
    {
        foreach (var property in page.GetType().GetProperties(Hidden).Where(p => p.CanWrite))
        {
            var type = property.PropertyType;
            var value = services.FirstOrDefault(type.IsInstanceOfType);
            if (value is null && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ILogger<>))
            {
                value = typeof(NullLogger<>).MakeGenericType(type.GenericTypeArguments).GetField("Instance")!.GetValue(null);
            }

            if (value is not null)
            {
                property.SetValue(page, value);
            }
        }

        await (Task)page.GetType().GetMethod(method, Hidden)!.Invoke(page, arguments)!;
    }
}
