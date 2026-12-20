using System.Runtime.InteropServices;
using Amisona.Core.Audio;
using Amisona.Core.Devices;
using Amisona.Core.Engine;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Amisona.Core.Windows;

/// <summary>
/// IDeviceCatalog over Windows' MMDevice API (spec 6.1). Create, use and dispose it on the engine thread:
/// COM callbacks are only queued, then handled there.
/// </summary>
public sealed class WasapiDeviceCatalog : IDeviceCatalog, IDisposable
{
    private static readonly PropertyKey FormFactorKey = new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    /// <summary>PKEY_Device_EnumeratorName: BTHENUM, BTHLE…, USB, HDAUDIO, ROOT and so on.</summary>
    private static readonly PropertyKey EnumeratorNameKey = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
    private static readonly Guid DeviceFormatKey = new("f19f064d-082c-4e27-bc73-6882a1bb8e4c");
    private static readonly TimeSpan FormatDebounce = TimeSpan.FromSeconds(1);
    private const int ElementNotFound = unchecked((int)0x80070490); // HRESULT_FROM_WIN32(ERROR_NOT_FOUND)

    private readonly MMDeviceEnumerator enumerator = new();
    private readonly IEngineDispatcher dispatcher;
    private readonly NotificationClient client;
    private readonly Dictionary<string, DeviceInfo> devices = new(StringComparer.Ordinal);
    private readonly Debouncer formatEvents;
    private volatile bool disposed;

    public WasapiDeviceCatalog(IEngineDispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        formatEvents = new Debouncer(dispatcher, FormatDebounce);

        // Registered before the snapshot, so a device that connects while it's taken (Describe opens an audio client
        // per device, which is slow) is still reported; classic Bluetooth sends no follow-up event. This runs on the
        // engine thread, so the callbacks only queue their work, and the handlers re-read the live state once the
        // constructor has returned.
        client = new NotificationClient(this);
        enumerator.RegisterEndpointNotificationCallback(client);
        try
        {
            foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active | DeviceState.Unplugged))
            {
                using var device = endpoint;
                if (Describe(device) is { } info)
                {
                    devices[info.Id] = info;
                }
            }

            DefaultOutputId = ReadDefault();
        }
        catch (Exception)
        {
            Dispose();
            throw;
        }
    }

    public IReadOnlyList<DeviceInfo> Devices => devices.Values.ToList();

    public string? DefaultOutputId { get; private set; }

    public event Action<DeviceInfo>? DeviceBecameActive;

    public event Action<DeviceInfo>? DeviceBecameInactive;

    public event Action<string?>? DefaultOutputChanged;

    public event Action<string>? DeviceFormatChanged;

    /// <summary>
    /// Opens an endpoint by ID for capture or playback. The caller owns the returned device; disposing it is
    /// optional (in NAudio 2.2.1 it only releases the volume and session helpers).
    /// </summary>
    /// <exception cref="ObjectDisposedException">The catalog was disposed.</exception>
    public MMDevice GetDevice(string id)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return enumerator.GetDevice(id);
    }

    /// <summary>Stops listening; work the callbacks already queued is dropped. Safe to call twice.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            enumerator.UnregisterEndpointNotificationCallback(client);
        }
        finally
        {
            enumerator.Dispose();
        }
    }

    private void OnStateChanged(string id)
    {
        if (disposed || !DeviceEvents.IsPlayback(id))
        {
            return;
        }

        devices.TryGetValue(id, out var before);
        DeviceInfo? after;
        try
        {
            using var device = enumerator.GetDevice(id);
            after = Describe(device);
            if (after is null)
            {
                // The endpoint exists but couldn't be read (busy or mid-change). That isn't a disconnect: keep the
                // snapshot as it is and raise nothing; the next event for this device reads it again.
                return;
            }
        }
        catch (COMException ex) when (ex.HResult == ElementNotFound)
        {
            after = null; // the only failure that means the endpoint is gone
        }
        catch (Exception)
        {
            return; // transient, as above
        }

        if (after is not null && after.State is EndpointState.Active or EndpointState.Unplugged)
        {
            devices[id] = after;
        }
        else
        {
            devices.Remove(id);
        }

        switch (DeviceEvents.Classify(before?.State, after?.State))
        {
            case ActivityChange.BecameActive:
                DeviceBecameActive?.Invoke(after!);
                break;
            case ActivityChange.BecameInactive:
                DeviceBecameInactive?.Invoke(after ?? before! with { State = EndpointState.NotPresent });
                break;
        }
    }

    private void OnDefaultChanged(string? id)
    {
        if (disposed || id == DefaultOutputId)
        {
            return; // Windows reports each change twice
        }

        DefaultOutputId = id;
        DefaultOutputChanged?.Invoke(id);
    }

    private void OnFormatChanged(string id)
    {
        if (disposed || !DeviceEvents.IsPlayback(id))
        {
            return;
        }

        formatEvents.Push(id, () =>
        {
            if (disposed)
            {
                return;
            }

            // Refreshes the snapshot (new mix format) and raises any activation that a failed read missed.
            OnStateChanged(id);
            DeviceFormatChanged?.Invoke(id);
        });
    }

    private string? ReadDefault()
    {
        if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Console))
        {
            return null;
        }

        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
        return device.ID;
    }

    private static DeviceInfo? Describe(MMDevice device)
    {
        try
        {
            var state = device.State switch
            {
                DeviceState.Active => EndpointState.Active,
                DeviceState.Unplugged => EndpointState.Unplugged,
                DeviceState.Disabled => EndpointState.Disabled,
                _ => EndpointState.NotPresent,
            };
            AudioFormat? mix = null;
            if (state == EndpointState.Active)
            {
                try
                {
                    using var audioClient = device.AudioClient;
                    mix = new AudioFormat(audioClient.MixFormat.SampleRate, audioClient.MixFormat.Channels);
                }
                catch (Exception)
                {
                    // Busy or mid-renegotiation; the device still counts as Active.
                }
            }

            var formFactor = ReadFormFactor(device);
            return new DeviceInfo(device.ID, device.FriendlyName, state, formFactor, mix, DeviceConnection.Classify(ReadEnumeratorName(device), formFactor));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static EndpointFormFactor ReadFormFactor(MMDevice device)
    {
        try
        {
            if (!device.Properties.Contains(FormFactorKey))
            {
                return EndpointFormFactor.Unknown;
            }

            return Convert.ToInt32(device.Properties[FormFactorKey].Value) switch
            {
                1 => EndpointFormFactor.Speakers,
                2 => EndpointFormFactor.LineLevel,
                3 => EndpointFormFactor.Headphones,
                5 => EndpointFormFactor.Headset,
                8 => EndpointFormFactor.Spdif,
                9 => EndpointFormFactor.DisplayAudio,
                10 => EndpointFormFactor.Unknown,
                _ => EndpointFormFactor.Other,
            };
        }
        catch (Exception)
        {
            return EndpointFormFactor.Unknown;
        }
    }

    private static string? ReadEnumeratorName(MMDevice device)
    {
        try
        {
            return device.Properties.Contains(EnumeratorNameKey) ? device.Properties[EnumeratorNameKey].Value as string : null;
        }
        catch (Exception)
        {
            return null; // the label is best-effort
        }
    }

    private sealed class NotificationClient(WasapiDeviceCatalog owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) =>
            owner.dispatcher.Post(() => owner.OnStateChanged(deviceId));

        public void OnDeviceAdded(string pwstrDeviceId) =>
            owner.dispatcher.Post(() => owner.OnStateChanged(pwstrDeviceId));

        public void OnDeviceRemoved(string deviceId) =>
            owner.dispatcher.Post(() => owner.OnStateChanged(deviceId));

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Render && role == Role.Console)
            {
                owner.dispatcher.Post(() => owner.OnDefaultChanged(defaultDeviceId));
            }
        }

        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
        {
            if (key.formatId == DeviceFormatKey && key.propertyId == 0)
            {
                owner.dispatcher.Post(() => owner.OnFormatChanged(pwstrDeviceId));
            }
        }
    }
}
