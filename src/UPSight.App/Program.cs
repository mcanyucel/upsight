// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;

namespace UPSight.App;

internal static class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        bool mock = args.Contains("--mock", StringComparer.OrdinalIgnoreCase);

        // One copy per mode, so the simulated UPS can run next to the real one.
        using SingleInstance instance = SingleInstance.Acquire(mock ? "UPSight.Mock" : "UPSight");
        if (!instance.IsFirst)
        {
            instance.ShowFirst();
            return;
        }

        BuildAvaloniaApp(instance).StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(null);

    private static AppBuilder BuildAvaloniaApp(SingleInstance? instance)
        => AppBuilder.Configure(() => new App { SingleInstance = instance })
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
