namespace Amisona.App.Motion;

/// <summary>
/// Whether things may move now (addendum 2.5). <see cref="SystemMotionPolicy"/> follows Windows' "Animation effects";
/// <see cref="WindowMotionPolicy"/> also needs the window to show. Tests use a fake.
/// </summary>
public interface IMotionPolicy
{
    bool AnimationsAllowed { get; }

    /// <summary>Raised on the UI thread when <see cref="AnimationsAllowed"/> changed.</summary>
    event EventHandler? Changed;
}
