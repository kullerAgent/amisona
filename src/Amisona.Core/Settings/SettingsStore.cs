using System.Text.Json;
using Amisona.Core.Devices;

namespace Amisona.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/> as JSON (spec 6.7).</summary>
public sealed class SettingsStore(string path) : ISettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        WriteIndented = true,
    };

    private readonly string path = Path.GetFullPath(path);
    private readonly object saveLock = new();

    public static string DefaultPath => PathIn("Amisona");

    /// <summary>Where the old version keeps its settings; this version only reads them (see CarriedOverSettingsStore).</summary>
    public static string OldDefaultPath => PathIn(OldName.DataFolder);

    /// <summary>
    /// Whether this place holds settings (or may: see <see cref="MayExist"/>), or the backup a damaged file was moved
    /// to. Once both are deleted, it counts as new again.
    /// </summary>
    internal bool HasBeenUsed => MayExist(path) || MayExist(BackupPath);

    private string BackupPath => Path.Combine(Path.GetDirectoryName(path)!, "settings.bad.json");

    public AppSettings Load() => Read().Settings;

    /// <summary>The settings in <paramref name="text"/>; null when it isn't valid JSON.</summary>
    internal static AppSettings? Parse(string text)
    {
        try
        {
            return Sanitize(JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new AppSettings());
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The settings, and whether they came from the file (see <see cref="SettingsFileState"/>).</summary>
    public SettingsReadResult Read()
    {
        if (!MayExist(path))
        {
            return new SettingsReadResult(new AppSettings(), SettingsFileState.Missing);
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Locked or unreadable: use defaults for this run and leave the file as it is.
            return new SettingsReadResult(new AppSettings(), SettingsFileState.Unreadable);
        }

        if (Parse(text) is { } settings)
        {
            return new SettingsReadResult(settings, SettingsFileState.Loaded);
        }

        try
        {
            File.Move(path, BackupPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The backup is locked or read-only, so the damaged file is still in place. Like a locked file, it
            // must not be saved over this session: it may be all that's left of the user's setup.
            return new SettingsReadResult(new AppSettings(), SettingsFileState.Unreadable);
        }

        return new SettingsReadResult(new AppSettings(), SettingsFileState.Corrupt);
    }

    /// <summary>
    /// False only when there is clearly no such file. File.Exists also says false when Windows denies access, and
    /// settings that can't be read must not be taken for missing ones: a save would replace them.
    /// </summary>
    internal static bool MayExist(string file)
    {
        try
        {
            return !File.GetAttributes(file).HasFlag(FileAttributes.Directory);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string PathIn(string folder) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder, "settings.json");

    /// <summary>
    /// Writes to a temporary file first, so a crash mid-save can't corrupt the settings.
    /// False when the file couldn't be written, e.g. locked by another program; the previous file stays as it was.
    /// </summary>
    public bool Save(AppSettings settings)
    {
        var temporary = path + ".tmp";
        lock (saveLock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
                File.Move(temporary, path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    // Nothing more to do: the next save overwrites the leftover file.
                }

                return false;
            }
        }
    }

    /// <summary>Hand-edited JSON can leave nulls in non-nullable properties ("captureDevice": {}, "id": null).</summary>
    private static AppSettings Sanitize(AppSettings settings)
    {
        var capture = settings.CaptureDevice is { } saved && Usable(saved.Id, saved.Name)
            ? new SavedDevice(saved.Id ?? "", saved.Name ?? "")
            : null;
        var outputs = (settings.Outputs ?? [])
            .Where(o => o is not null && Usable(o.Id, o.Name))
            .Select(o => o with
            {
                Id = o.Id ?? "",
                Name = o.Name ?? "",
                Volume = Math.Clamp(o.Volume, 0, 100),
                DelayMs = Math.Clamp(o.DelayMs, 0, 500),
            })
            .DistinctBy(o => (o.Id, o.Id.Length == 0 ? o.Name : ""))
            .ToList();
        return settings with { CaptureDevice = capture, Outputs = outputs };
    }

    private static bool Usable(string? id, string? name) => !string.IsNullOrWhiteSpace(id) || !string.IsNullOrWhiteSpace(name);
}
