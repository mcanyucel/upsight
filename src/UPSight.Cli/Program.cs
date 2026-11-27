// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Cli;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("upsight currently supports Windows only.");
    return ExitCodes.Usage;
}

return args switch
{
    ["list"] => Commands.List(),
    ["probe"] => await Commands.ProbeAsync(),
    [] or ["help"] or ["-h"] or ["--help"] => Commands.Usage(Console.Out, ExitCodes.Ok),
    _ => Commands.Usage(Console.Error, ExitCodes.Usage),
};
