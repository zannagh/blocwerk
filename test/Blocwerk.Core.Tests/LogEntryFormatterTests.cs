// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Web.State;
using Serilog.Events;
using Serilog.Parsing;

namespace Blocwerk.Core.Tests;

/// <summary>What a visitor sends can never look like a log entry of its own on the console.</summary>
public class LogEntryFormatterTests
{
    private const string Prefix = @"\[\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} [+-]\d\d:\d\d INF\] ";
    private const string Forged = "[2026-12-22 00:00:00.000 +00:00 INF] Signed in";

    [Fact]
    public void AnOrdinaryEntry_IsOneDatedLine() =>
        Assert.Matches($"^{Prefix}Slow request /walls\tdone\n$", Write("Slow request {Value:l}\tdone", "/walls"));

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\u0085")]
    [InlineData("\u2028")]
    public void ALineBreakInAValue_CannotStartAnEntry(string lineBreak)
    {
        var text = Write("Slow request {Value:l}", $"/walls{lineBreak}{Forged}");

        Assert.Single(Entries(text));
        Assert.EndsWith($"Slow request /walls\n  {Forged}\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnException_KeepsItsLines_UnderItsEntry()
    {
        var text = Write("Failed", exception: new InvalidOperationException($"first\n{Forged}"));

        Assert.Single(Entries(text));
        Assert.EndsWith($"Failed\n  System.InvalidOperationException: first\n  {Forged}\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ATerminalCode_IsWrittenOut_NotSent() =>
        Assert.EndsWith("Name \\u001b[2Kx\\u0008\n", Write("Name {Value:l}", "\u001b[2Kx\b"), StringComparison.Ordinal);

    private static List<string> Entries(string text) =>
        text.Split('\n').Where(line => Regex.IsMatch(line, $"^{Prefix}")).ToList();

    private static string Write(string template, string? value = null, Exception? exception = null)
    {
        LogEventProperty[] properties = value is null ? [] : [new LogEventProperty("Value", new ScalarValue(value))];
        var entry = new LogEvent(
            DateTimeOffset.UtcNow,
            LogEventLevel.Information,
            exception,
            new MessageTemplateParser().Parse(template),
            properties);
        using var output = new StringWriter();
        new LogEntryFormatter().Format(entry, output);
        return output.ToString();
    }
}
