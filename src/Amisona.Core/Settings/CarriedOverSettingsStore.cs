using Amisona.Core.Logging;

namespace Amisona.Core.Settings;

/// <summary>
/// The settings, carried over once from the old version. If the new place has none, not even a damaged file's backup,
/// and the old one does, reading copies them first; from then on only the new place is used. The old file is only
/// ever read, so the old version still has it. Use this only while the old version can't be running (see OneCopy), or
/// it could be saving.
/// </summary>
public sealed class CarriedOverSettingsStore(string oldPath, string newPath, ILog log) : ISettingsStore
{
    private readonly SettingsStore store = new(newPath);

    internal string OldPath { get; } = Path.GetFullPath(oldPath);

    internal string NewPath { get; } = Path.GetFullPath(newPath);

    /// <summary>The real settings. Tests must never read or save through it.</summary>
    public static CarriedOverSettingsStore ForThisApp(ILog log) => new(SettingsStore.OldDefaultPath, SettingsStore.DefaultPath, log);

    /// <summary>
    /// If the old file can't be read, the result is <see cref="SettingsFileState.Unreadable"/>: nothing is saved this
    /// time, so the next start can still copy it. If the copy can't be written, the old values are used from memory.
    /// </summary>
    public SettingsReadResult Read()
    {
        if (store.HasBeenUsed || !SettingsStore.MayExist(OldPath))
        {
            return store.Read();
        }

        byte[] content;
        try
        {
            content = File.ReadAllBytes(OldPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error($"Couldn't read the settings from {OldName.Display} to copy them", ex);
            return new SettingsReadResult(new AppSettings(), SettingsFileState.Unreadable);
        }

        try
        {
            Copy(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error($"Couldn't copy the settings from {OldName.Display}; using them without the copy", ex);
            return FromMemory(content);
        }

        log.Info($"Copied the settings from {OldName.Display}");
        return store.Read();
    }

    public bool Save(AppSettings settings) => store.Save(settings);

    /// <summary>
    /// Through a temporary file, so a crash can't leave half a copy, and never over an existing file. The content is
    /// written rather than the file copied: a copy would keep attributes such as read-only, which would block saving.
    /// </summary>
    private void Copy(byte[] content)
    {
        var temporary = NewPath + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(NewPath)!);
        try
        {
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, NewPath, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Nothing more to do: the next copy or save overwrites the leftover file.
            }

            throw;
        }
    }

    private static SettingsReadResult FromMemory(byte[] content)
    {
        using var reader = new StreamReader(new MemoryStream(content));
        return SettingsStore.Parse(reader.ReadToEnd()) is { } settings
            ? new SettingsReadResult(settings, SettingsFileState.Loaded)
            : new SettingsReadResult(new AppSettings(), SettingsFileState.Missing);
    }
}
