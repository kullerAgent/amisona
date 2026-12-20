using Amisona.Core.Audio;
using Amisona.Core.Windows;

namespace Amisona.Core.Hosting;

public static class LatencyEstimate
{
    /// <summary>
    /// What the app adds before a copy is heard, measured live (spec 7: "app adds about N ms"): the capture's poll,
    /// the audio the output holds (its smoothed fill, the 90 ms safety margin), the user's delay and the player's
    /// buffer. Not rounded: the window rounds it, so it can keep a steady number while the fill wanders. Each
    /// device's own Bluetooth delay comes on top and can't be measured.
    /// </summary>
    public static double Milliseconds(PipelineStats stats, int delayMs) =>
        LoopbackCaptureSource.PollMilliseconds + stats.SmoothedFillMilliseconds + delayMs + WasapiOutputChannel.LatencyMilliseconds;
}
