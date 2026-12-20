namespace Amisona.Core.Audio;

/// <summary>
/// Keeps a buffer's smoothed fill at a target by nudging the resampling ratio (spec 6.4).
/// <see cref="Correction"/> above 1 means "consume input faster"; it multiplies the source rate given to the resampler.
/// </summary>
public sealed class DriftController
{
    private readonly double targetMs;
    private readonly double maxAdjust;
    private readonly double kp;
    private readonly double ki;
    private readonly double smoothingSeconds;
    private double integral;
    private bool hasFill;

    /// <param name="targetMs">Fill to hold, in ms of source audio.</param>
    /// <param name="maxAdjust">Largest correction either way (0.005 = ±0.5 %).</param>
    /// <param name="kp">Proportional gain per ms of error (5 ms off → 0.3 %).</param>
    /// <param name="ki">Integral gain per ms·s of accumulated error; removes a steady drift.</param>
    /// <param name="smoothingSeconds">Time constant of the fill's moving average.</param>
    public DriftController(double targetMs, double maxAdjust = 0.005, double kp = 0.0006, double ki = 0.0001, double smoothingSeconds = 1.0)
    {
        this.targetMs = targetMs;
        this.maxAdjust = maxAdjust;
        this.kp = kp;
        this.ki = ki;
        this.smoothingSeconds = smoothingSeconds;
    }

    public double SmoothedFillMs { get; private set; }

    public double Correction { get; private set; } = 1.0;

    /// <summary>Feeds the current fill and the time since the previous update; returns the new correction.</summary>
    public double Update(double fillMs, double elapsedSeconds)
    {
        if (!hasFill)
        {
            SmoothedFillMs = fillMs;
            hasFill = true;
        }
        else
        {
            var alpha = 1 - Math.Exp(-elapsedSeconds / smoothingSeconds);
            SmoothedFillMs += alpha * (fillMs - SmoothedFillMs);
        }

        var error = SmoothedFillMs - targetMs;
        var integralLimit = maxAdjust / ki;
        integral = Math.Clamp(integral + error * elapsedSeconds, -integralLimit, integralLimit);
        Correction = 1 + Math.Clamp(kp * error + ki * integral, -maxAdjust, maxAdjust);
        return Correction;
    }

    /// <summary>Restarts the moving average at a new level (after a trim); keeps the learned drift.</summary>
    public void ResetFill(double fillMs)
    {
        SmoothedFillMs = fillMs;
        hasFill = true;
    }
}
