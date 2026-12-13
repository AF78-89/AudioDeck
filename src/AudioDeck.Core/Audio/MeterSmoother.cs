namespace AudioDeck.Core.Audio;

/// <summary>
/// Ballistics for a VU/peak meter: instant attack, linear release, and a peak-hold marker.
/// One instance per meter; call <see cref="Update"/> once per UI frame.
/// </summary>
public sealed class MeterSmoother
{
    /// <summary>Meter units (0..1) the level falls per second.</summary>
    public double ReleasePerSecond { get; init; } = 1.6;

    /// <summary>How long the peak marker stays before it starts to fall.</summary>
    public TimeSpan PeakHold { get; init; } = TimeSpan.FromMilliseconds(1200);

    /// <summary>Meter units per second the peak marker falls after the hold expires.</summary>
    public double PeakReleasePerSecond { get; init; } = 0.6;

    public double Level { get; private set; }

    public double Peak { get; private set; }

    private double _peakAge;

    /// <param name="target">New meter position 0..1 (already log-scaled).</param>
    /// <param name="elapsedSeconds">Time since the previous update.</param>
    /// <returns>True when the visual output changed (lets the UI skip redundant renders).</returns>
    public bool Update(double target, double elapsedSeconds)
    {
        target = double.IsNaN(target) ? 0 : Math.Clamp(target, 0, 1);
        elapsedSeconds = Math.Clamp(elapsedSeconds, 0, 0.25);

        var oldLevel = Level;
        var oldPeak = Peak;

        Level = target >= Level
            ? target
            : Math.Max(target, Level - (ReleasePerSecond * elapsedSeconds));

        if (Level >= Peak)
        {
            Peak = Level;
            _peakAge = 0;
        }
        else
        {
            _peakAge += elapsedSeconds;
            if (_peakAge > PeakHold.TotalSeconds)
            {
                Peak = Math.Max(Level, Peak - (PeakReleasePerSecond * elapsedSeconds));
            }
        }

        return Math.Abs(oldLevel - Level) > 0.002 || Math.Abs(oldPeak - Peak) > 0.002;
    }

    public void Reset()
    {
        Level = 0;
        Peak = 0;
        _peakAge = 0;
    }
}
