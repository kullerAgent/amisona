namespace Amisona.Core.Audio;

/// <summary>
/// The "Test sound": two short notes (A5, then E6), 120 ms each, with 5 ms fades, mixed on top of whatever plays.
/// A trigger can ask for a lead-in of silence first (addendum 4.2), which counts as playing. A trigger while the chime
/// plays is ignored, so a double-click doesn't restart it with a tick.
/// <see cref="Trigger"/>, <see cref="IsPlaying"/> and <see cref="Gain"/> are safe from any thread; <see cref="MixInto"/>
/// runs on the audio thread.
/// </summary>
public sealed class Chime
{
    private const double NoteSeconds = 0.12;
    private const float Amplitude = 0.3f;
    private static readonly TimeSpan MaxLeadIn = TimeSpan.FromSeconds(10);
    private static readonly double[] Notes = [880.0, 1318.5];

    private readonly AudioFormat format;
    private readonly int noteFrames;
    private readonly int totalFrames;
    private readonly int fadeFrames;
    /// <summary>Frames played since the trigger, the lead-in included; -1 while silent.</summary>
    private int position = -1;
    private int triggered;

    /// <summary>The lead-in the last trigger asked for, in frames; written before <see cref="triggered"/>.</summary>
    private int requestedLeadFrames;

    /// <summary>The lead-in of the chime that plays now; only the audio thread uses it.</summary>
    private int leadFrames;
    private float gain = 1f;

    public Chime(AudioFormat format)
    {
        this.format = format;
        noteFrames = (int)(format.SampleRate * NoteSeconds);
        totalFrames = noteFrames * Notes.Length;
        fadeFrames = Math.Max(1, format.SampleRate / 200);
    }

    // Reads the flag first: MixInto sets position before it clears the flag, so a cleared flag means
    // position is already visible and IsPlaying never reads false while a trigger is being taken.
    public bool IsPlaying => Volatile.Read(ref triggered) == 1 || Volatile.Read(ref position) >= 0;

    /// <summary>
    /// Scales the chime, 0 to 1 (default 1). The output sets it from its volume curve, so the chime follows the
    /// output's volume like the music does.
    /// </summary>
    public float Gain
    {
        get => Volatile.Read(ref gain);
        set => Volatile.Write(ref gain, Math.Clamp(value, 0f, 1f));
    }

    /// <summary>
    /// Starts the chime, after <paramref name="leadIn"/> of silence (none by default; at most <see cref="MaxLeadIn"/>).
    /// A lead-in counts only for a trigger that starts a chime: one that arrives while a chime plays is ignored,
    /// lead-in and all.
    /// </summary>
    public void Trigger(TimeSpan leadIn = default)
    {
        var seconds = Math.Clamp(leadIn.TotalSeconds, 0, MaxLeadIn.TotalSeconds);
        Volatile.Write(ref requestedLeadFrames, (int)(seconds * format.SampleRate));
        Volatile.Write(ref triggered, 1);
    }

    public void MixInto(Span<float> samples)
    {
        if (Volatile.Read(ref triggered) == 1)
        {
            if (position < 0)
            {
                leadFrames = Volatile.Read(ref requestedLeadFrames);
                Volatile.Write(ref position, 0);
            }

            // A trigger that lands between the read above and this write arrives while the chime plays,
            // so dropping it is the same as ignoring it.
            Volatile.Write(ref triggered, 0);
        }

        if (position < 0)
        {
            return;
        }

        var level = Amplitude * Gain;
        var frames = samples.Length / format.Channels;
        var end = leadFrames + totalFrames;
        for (var frame = 0; frame < frames && position < end; frame++, position++)
        {
            if (position < leadFrames)
            {
                continue;
            }

            var played = position - leadFrames;
            var note = played / noteFrames;
            var inNote = played % noteFrames;
            var envelope = Math.Min(1.0, Math.Min(inNote, noteFrames - 1 - inNote) / (double)fadeFrames);
            var value = (float)(Math.Sin(2 * Math.PI * Notes[note] * inNote / format.SampleRate) * envelope) * level;
            for (var channel = 0; channel < format.Channels; channel++)
            {
                samples[frame * format.Channels + channel] += value;
            }
        }

        if (position >= end)
        {
            Volatile.Write(ref position, -1);
        }
    }
}
