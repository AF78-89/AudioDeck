namespace AudioDeck.Core.Audio;

/// <summary>Volume conversions shared by UI, macros and profiles.</summary>
public static class VolumeMath
{
    /// <summary>Lower bound of the meter display, in dBFS.</summary>
    public const float MeterFloorDb = -60f;

    public static float Clamp01(float value) =>
        float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);

    /// <summary>0..1 scalar → integer percent 0..100 (rounded half away from zero).</summary>
    public static int ToPercent(float scalar) =>
        (int)MathF.Round(Clamp01(scalar) * 100f, MidpointRounding.AwayFromZero);

    public static float FromPercent(double percent) =>
        Clamp01((float)(percent / 100.0));

    /// <summary>Applies a step in percent points and snaps to whole percents, e.g. macro "+5%".</summary>
    public static float Step(float current, int deltaPercent) =>
        FromPercent(ToPercent(current) + deltaPercent);

    /// <summary>
    /// Converts a linear peak amplitude (IAudioMeterInformation) to a 0..1 meter position on a
    /// logarithmic scale from <see cref="MeterFloorDb"/> to 0 dBFS, which matches how loudness is perceived.
    /// </summary>
    public static float AmplitudeToMeter(float amplitude)
    {
        if (!(amplitude > 0f))
        {
            return 0f;
        }

        var db = 20f * MathF.Log10(MathF.Min(amplitude, 1f));
        return Clamp01((db - MeterFloorDb) / -MeterFloorDb);
    }
}
