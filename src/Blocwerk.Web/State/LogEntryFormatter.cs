// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;

namespace Blocwerk.Web.State;

/// <summary>
/// Writes one log entry to the console: a dated line, then its further lines (an exception, a text with line breaks)
/// indented. Only a new entry starts at the first column, so a line break in something a visitor sent, such as a request
/// path, cannot pass for an entry of its own. Other control characters are written as their code.
/// </summary>
public sealed class LogEntryFormatter : ITextFormatter
{
    private const string Indent = "  ";

    private readonly MessageTemplateTextFormatter template = new(
        "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {Message:lj}{NewLine}{Exception}",
        CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public void Format(LogEvent logEvent, TextWriter output)
    {
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        template.Format(logEvent, text);
        output.Write(AsOneEntry(text.ToString().TrimEnd('\r', '\n')));
        output.Write('\n');
    }

    private static string AsOneEntry(string text)
    {
        if (!text.Any(NeedsCare))
        {
            return text;
        }

        var entry = new StringBuilder(text.Length + 64);
        foreach (var c in text.ReplaceLineEndings("\n"))
        {
            if (c == '\n')
            {
                entry.Append(c).Append(Indent);
            }
            else if (NeedsCare(c))
            {
                entry.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}");
            }
            else
            {
                entry.Append(c);
            }
        }

        return entry.ToString();
    }

    private static bool NeedsCare(char c) => (char.IsControl(c) && c != '\t') || c is '\u2028' or '\u2029';
}
