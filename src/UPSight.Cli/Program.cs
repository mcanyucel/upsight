// SPDX-License-Identifier: GPL-3.0-or-later

using System.CommandLine;
using UPSight.Cli;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("upsight currently supports Windows only.");
    return ExitCodes.Usage;
}

ParseResult command = Commands.CreateRoot().Parse(args);
if (command.Errors.Count > 0)
{
    // The default action prints the errors and the help text. Our exit code says why it stopped.
    await command.InvokeAsync();
    return ExitCodes.Usage;
}

return await command.InvokeAsync();
