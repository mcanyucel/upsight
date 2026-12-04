// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Win32;
using UPSight.App.Startup;

namespace UPSight.App.Tests;

// Uses a key of its own under HKEY_CURRENT_USER\Software, deleted afterwards: never the real Run key.
public sealed class RunKeyStartupTests : IDisposable
{
    private const string Executable = @"C:\Apps\UPSight\UPSight.App.exe";

    private readonly string _keyPath = $@"Software\UPSight-tests-{Guid.NewGuid():N}";

    [Fact]
    public void Starts_the_app_hidden()
    {
        Assert.Equal(@"""C:\Apps\UPSight\UPSight.App.exe"" --hidden", new RunKeyStartup(Executable, _keyPath).Command);
    }

    [Fact]
    public void Writes_and_removes_its_value()
    {
        RunKeyStartup startup = new(Executable, _keyPath);
        Assert.False(startup.IsEnabled);

        startup.SetEnabled(true);

        Assert.True(startup.IsEnabled);
        Assert.Equal(startup.Command, Value());

        startup.SetEnabled(false);

        Assert.False(startup.IsEnabled);
        Assert.Null(Value());
    }

    [Fact]
    public void Another_copy_registered_does_not_count()
    {
        new RunKeyStartup(@"D:\Old\UPSight.App.exe", _keyPath).SetEnabled(true);

        Assert.False(new RunKeyStartup(Executable, _keyPath).IsEnabled);
    }

    [Fact]
    public void Turning_off_what_is_not_there_is_fine()
    {
        new RunKeyStartup(Executable, _keyPath).SetEnabled(false);

        Assert.Null(Value());
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

    private string? Value()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(RunKeyStartup.ValueName) as string;
    }
}
