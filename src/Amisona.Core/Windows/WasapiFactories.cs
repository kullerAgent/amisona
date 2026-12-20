using Amisona.Core.Devices;
using Amisona.Core.Engine;

namespace Amisona.Core.Windows;

/// <summary>Creates captures on the engine thread from catalog devices.</summary>
public sealed class WasapiCaptureFactory(WasapiDeviceCatalog catalog) : IAudioCaptureFactory
{
    public IAudioCapture Create(DeviceInfo device) => new LoopbackCaptureSource(catalog.GetDevice(device.Id));
}

/// <summary>Creates outputs on the engine thread from catalog devices.</summary>
public sealed class WasapiOutputFactory(WasapiDeviceCatalog catalog) : IAudioOutputFactory
{
    public IAudioOutput Create(DeviceInfo device) => new WasapiOutputChannel(device.Id, () => catalog.GetDevice(device.Id));
}
