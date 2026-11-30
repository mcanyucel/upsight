// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Cli.Watch;

/// <summary>Writes <c>upsight watch</c> lines to the console, in colour when that makes sense.</summary>
internal sealed class ConsoleLineWriter(bool useColor)
{
    /// <summary>
    /// True unless colour was turned off with <c>--no-color</c> or the <c>NO_COLOR</c>
    /// environment variable (https://no-color.org), or the output goes to a file or pipe.
    /// </summary>
    public static bool ShouldUseColor(bool noColorOption) =>
        !noColorOption
        && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))
        && !Console.IsOutputRedirected;

    /// <summary>Writes a line that should step back, such as the column titles.</summary>
    public void WriteDim(string text) => WriteLine(text, ConsoleColor.DarkGray);

    /// <summary>Writes one reading or error line.</summary>
    public void Write(WatchLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        Console.Write(line.Plain);
        WriteLine(line.Highlighted, ColorFor(line.Severity));
    }

    private static ConsoleColor ColorFor(Severity severity) => severity switch
    {
        Severity.Ok => ConsoleColor.Green,
        Severity.Notice => ConsoleColor.Cyan,
        Severity.Warning => ConsoleColor.Yellow,
        _ => ConsoleColor.Red,
    };

    private void WriteLine(string text, ConsoleColor color)
    {
        if (!useColor)
        {
            Console.WriteLine(text);
            return;
        }

        Console.ForegroundColor = color;
        try
        {
            Console.Write(text);
        }
        finally
        {
            // Reset before the line break, so the colour never leaks into the next line or
            // into the prompt after Ctrl+C.
            Console.ResetColor();
            Console.WriteLine();
        }
    }
}
