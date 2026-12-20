using System.Runtime.InteropServices;
using Amisona.Core.Engine;

namespace Amisona.Core.Tests.Engine;

public class AudioErrorsTests
{
    private const int FormatNotSupported = unchecked((int)0x88890008); // AUDCLNT_E_UNSUPPORTED_FORMAT

    [Fact]
    public void Exclusive_use_by_another_app_is_explained()
    {
        var text = AudioErrors.Describe(new COMException("Exception from HRESULT: 0x8889000A", AudioErrors.DeviceInUse));

        Assert.StartsWith("Another app is using this device on its own (exclusive mode).", text);
        Assert.EndsWith("(0x8889000A)", text);
    }

    [Fact]
    public void Exclusive_use_is_recognised_however_deep_and_is_not_a_lost_device()
    {
        var wrapped = new AggregateException(new InvalidOperationException("playback failed", new COMException("busy", AudioErrors.DeviceInUse)));

        Assert.True(AudioErrors.IsDeviceInUse(wrapped));
        Assert.False(AudioErrors.IsDeviceLost(wrapped));
        Assert.False(AudioErrors.IsDeviceInUse(new COMException("gone", AudioErrors.DeviceInvalidated)));
        Assert.False(AudioErrors.IsDeviceInUse(new InvalidOperationException("device busy")));
    }

    [Fact]
    public void A_vanished_device_is_explained_with_its_code_and_counts_as_lost()
    {
        var error = new COMException("Exception from HRESULT: 0x88890004", AudioErrors.DeviceInvalidated);

        Assert.Equal("The device went away or changed its format. (0x88890004)", AudioErrors.Describe(error));
        Assert.True(AudioErrors.IsDeviceLost(error));
    }

    [Fact]
    public void Other_audio_errors_keep_their_message_and_add_the_code()
    {
        Assert.Equal("Format not supported (0x88890008)", AudioErrors.Describe(new COMException("Format not supported.", FormatNotSupported)));
    }

    [Fact]
    public void A_message_that_already_shows_the_code_is_not_repeated()
    {
        Assert.Equal("Exception from HRESULT: 0x88890008", AudioErrors.Describe(new COMException("Exception from HRESULT: 0x88890008", FormatNotSupported)));
    }

    [Fact]
    public void Other_exceptions_keep_their_message()
    {
        var error = new InvalidOperationException("device busy");

        Assert.Equal("device busy", AudioErrors.Describe(error));
        Assert.False(AudioErrors.IsDeviceLost(error));
    }

    [Fact]
    public void A_wrapped_audio_error_is_found_however_deep()
    {
        var once = new InvalidOperationException("playback failed", new COMException("gone", AudioErrors.DeviceInvalidated));
        var twice = new AggregateException(new InvalidOperationException("playback failed", new COMException("busy", AudioErrors.DeviceInUse)));

        Assert.True(AudioErrors.IsDeviceLost(once));
        Assert.Equal("The device went away or changed its format. (0x88890004)", AudioErrors.Describe(once));
        Assert.StartsWith("Another app is using this device on its own", AudioErrors.Describe(twice));
        Assert.False(AudioErrors.IsDeviceLost(twice));
    }
}
