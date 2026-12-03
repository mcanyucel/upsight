// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using UPSight.Core.Settings;

namespace UPSight.App;

/// <summary>
/// The settings file (<see cref="SettingsJson"/>): read once when made, written on every save. A
/// missing file means the defaults; it is written on the first save. Use it on the UI thread only.
/// </summary>
public sealed class SettingsStore
{
    private readonly string _path;

    /// <param name="path">The file, such as <c>%APPDATA%\UPSight\settings.json</c>. Its folder is created on save.</param>
    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _path = path;
        (Current, Problem) = Load(path);
    }

    /// <summary>The settings in use.</summary>
    public AppSettings Current { get; private set; }

    /// <summary>What was wrong in the file when it was read, or null. Cleared by a save.</summary>
    public string? Problem { get; private set; }

    /// <summary>Raised after a save changed <see cref="Current"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>Writes the settings and makes them current.</summary>
    /// <exception cref="ArgumentException">The settings are not valid (see <see cref="AppSettings.Validate"/>).</exception>
    /// <exception cref="IOException">The file cannot be written; the current settings stay.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be written; the current settings stay.</exception>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string json = SettingsJson.Write(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);

        // Written next to it, then moved over it: a crash or power cut leaves the old file or the
        // new one, never half of one.
        string temporary = _path + ".tmp";
        using (FileStream file = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json));
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, _path, overwrite: true);

        bool changed = settings != Current;
        Current = settings;
        Problem = null;
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static (AppSettings Settings, string? Problem) Load(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (AppSettings.Default, null); // the first start
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (AppSettings.Default, $"Settings not read, using the defaults: {ex.Message}");
        }

        SettingsReadResult read = SettingsJson.Read(json);
        return read.Problems.Count == 0
            ? (read.Settings, null)
            : (read.Settings, $"Some settings in {Path.GetFileName(path)} were wrong and use their defaults: {string.Join("; ", read.Problems)}");
    }
}
