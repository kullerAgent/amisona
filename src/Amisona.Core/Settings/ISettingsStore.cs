namespace Amisona.Core.Settings;

public enum SettingsFileState
{
    /// <summary>Read and used.</summary>
    Loaded,

    /// <summary>No file yet: the first run.</summary>
    Missing,

    /// <summary>Not valid JSON: moved aside as settings.bad.json, defaults used.</summary>
    Corrupt,

    /// <summary>
    /// Locked or not readable, or damaged and couldn't be moved aside: defaults used, and the file must not be saved
    /// over this session.
    /// </summary>
    Unreadable,
}

public sealed record SettingsReadResult(AppSettings Settings, SettingsFileState State);

/// <summary>Where the app keeps <see cref="AppSettings"/> (spec 6.7); the engine host uses a fake in tests.</summary>
public interface ISettingsStore
{
    SettingsReadResult Read();

    /// <summary>False when the file couldn't be written; the previous file stays as it was.</summary>
    bool Save(AppSettings settings);
}
