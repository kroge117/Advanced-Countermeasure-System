using System;

namespace AdvancedCountermeasureSystem;

internal static class RadarSeekerClassification
{
    internal static bool IsRadarSeeker(string seekerType)
    {
        if (string.IsNullOrEmpty(seekerType)) return false;
        return seekerType.IndexOf("SARH", StringComparison.OrdinalIgnoreCase) >= 0
            || seekerType.IndexOf("ARH", StringComparison.OrdinalIgnoreCase) >= 0
            || seekerType.IndexOf("Radar", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
