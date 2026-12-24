using BepInEx.Configuration;
using UnityEngine;

namespace AdvancedCountermeasureSystem;

// Direct port of Boscali Summer's ChaffRules with configurable probability tuning.
internal static class ChaffRules
{
    public const int MinLoad = 32;
    public const int Grouping = 2;
    public const float Interval = 0.08f, SalvoSeconds = 0.3f, BundleSeconds = 6f;

    private static ConfigEntry<float> baseChanceScale;
    private static ConfigEntry<float> maximumChance;
    private static ConfigEntry<float> minimumChance;
    private static ConfigEntry<float> rangeReferenceMeters;
    private static ConfigEntry<float> minimumRangeFactor;
    private static ConfigEntry<float> maximumRangeFactor;
    private static ConfigEntry<float> beamAspectFloor;
    private static ConfigEntry<float> beamAspectWeight;
    private static ConfigEntry<float> terminalStartRangeMeters;
    private static ConfigEntry<float> terminalFullEffectRangeMeters;
    private static ConfigEntry<float> closeRangeChanceMultiplier;
    private static ConfigEntry<float> retryIntervalSeconds;
    private static ConfigEntry<float> exposureWindowSeconds;
    private static ConfigEntry<float> repeatAttemptChanceRetention;
    private static ConfigEntry<float> disruptionSeconds;
    private static ConfigEntry<int> balanceDefaultsVersion;
    private static ConfigEntry<int> maxChecksPerExposure;
    private static ConfigEntry<int> chaffCapacity;

    public static float RetryIntervalSeconds => Mathf.Max(0.1f, retryIntervalSeconds?.Value ?? 0.5f);
    public static float ExposureWindowSeconds => Mathf.Max(0.1f, exposureWindowSeconds?.Value ?? BundleSeconds);
    public static float RepeatAttemptChanceRetention => Mathf.Clamp01(repeatAttemptChanceRetention?.Value ?? 0.9f);
    public static int MaxChecksPerExposure => Mathf.Clamp(maxChecksPerExposure?.Value ?? 4, 1, 24);
    public static float DisruptionSeconds => Mathf.Clamp(disruptionSeconds?.Value ?? 1.25f, 0.1f, 5f);
    public static int ChaffCapacity => Mathf.Clamp(chaffCapacity?.Value ?? 120, 1, 2000);

    public static void Bind(ConfigFile config)
    {
        const string section = "Radar Seduction";
        baseChanceScale = config.Bind(section, "BaseChanceScale", 0.36f, "Base coefficient from the Boscali formula; supports reaching the configured per-check cap at maximum range and beam aspect.");
        maximumChance = config.Bind(section, "MaximumChance", 0.45f, "Hard upper bound for the first seduction roll in one exposure.");
        minimumChance = config.Bind(section, "MinimumChance", 0.03f, "Pre-terminal floor from the Boscali formula.");
        rangeReferenceMeters = config.Bind(section, "RangeReferenceMeters", 6000f, "Distance used to normalize missile range.");
        minimumRangeFactor = config.Bind(section, "MinimumRangeFactor", 0.2f, "Lower clamp for normalized range.");
        maximumRangeFactor = config.Bind(section, "MaximumRangeFactor", 1.3f, "Upper clamp for normalized range.");
        beamAspectFloor = config.Bind(section, "BeamAspectFloor", 0.35f, "Aspect multiplier for head-on or tail-on geometry.");
        beamAspectWeight = config.Bind(section, "BeamAspectWeight", 0.65f, "Additional effectiveness from beam geometry.");
        terminalStartRangeMeters = config.Bind(section, "TerminalStartRangeMeters", 2000f, "At or below this range the close-terminal multiplier applies.");
        terminalFullEffectRangeMeters = config.Bind(section, "TerminalFullEffectRangeMeters", 6000f, "Range where the close-terminal penalty has faded.");
        closeRangeChanceMultiplier = config.Bind(section, "CloseRangeChanceMultiplier", 0.5f, "Chance multiplier at or inside terminal start range; retains a close-range penalty.");
        retryIntervalSeconds = config.Bind(section, "RetryIntervalSeconds", 0.5f, "Minimum time between independent checks against the same missile.");
        exposureWindowSeconds = config.Bind(section, "ExposureWindowSeconds", BundleSeconds, "Failed-attempt history expires after this long without another chaff check.");
        repeatAttemptChanceRetention = config.Bind(section, "RepeatAttemptChanceRetention", 0.9f, "Each repeat roll uses this fraction of the previous roll's chance; failures never make a missile permanently immune.");
        maxChecksPerExposure = config.Bind(section, "MaxChecksPerExposure", 4, new ConfigDescription("Maximum independent checks per missile in one six-second exposure; limits cumulative odds while allowing later exposures to retry.", new AcceptableValueRange<int>(1, 24)));
        disruptionSeconds = config.Bind(section, "DisruptionSeconds", 1.25f, new ConfigDescription("Time the original aircraft target cannot be reassigned after successful seduction.", new AcceptableValueRange<float>(0.1f, 5f)));
        chaffCapacity = config.Bind("Ammunition", "ChaffCapacity", 120, new ConfigDescription("Chaff rounds carried by the local aircraft.", new AcceptableValueRange<int>(1, 2000)));
        balanceDefaultsVersion = config.Bind(section, "BalanceDefaultsVersion", 0, "Internal migration marker for ACS balance defaults.");

        // Existing configs persist old defaults across upgrades. Migrate only untouched
        // defaults so explicit user tuning remains intact.
        if (balanceDefaultsVersion.Value < 3)
        {
            if (Mathf.Approximately(baseChanceScale.Value, 0.22f) || Mathf.Approximately(baseChanceScale.Value, 0.24f)) baseChanceScale.Value = 0.36f;
            if (Mathf.Approximately(maximumChance.Value, 0.25f) || Mathf.Approximately(maximumChance.Value, 0.30f)) maximumChance.Value = 0.45f;
            if (Mathf.Approximately(closeRangeChanceMultiplier.Value, 0.15f) || Mathf.Approximately(closeRangeChanceMultiplier.Value, 0.35f)) closeRangeChanceMultiplier.Value = 0.5f;
            if (Mathf.Approximately(retryIntervalSeconds.Value, 0.75f)) retryIntervalSeconds.Value = 0.5f;
            if (Mathf.Approximately(repeatAttemptChanceRetention.Value, 0.5f) || Mathf.Approximately(repeatAttemptChanceRetention.Value, 0.8f)) repeatAttemptChanceRetention.Value = 0.9f;
            balanceDefaultsVersion.Value = 3;
        }
    }

    public static int Load(int flaresMax) => flaresMax > MinLoad ? flaresMax : MinLoad;

    public static bool NextIsChaff(int activeIndex, int stationCount) =>
        stationCount > 0 && activeIndex >= stationCount - 1;

    public static bool ShouldRun(bool salvo, bool selectedAndHeld, int ammo) =>
        (salvo || selectedAndHeld) && ammo > 0;

    public static bool IsRadarSeeker(string seekerType)
    {
        return RadarSeekerClassification.IsRadarSeeker(seekerType);
    }

    public static float SeduceChance(float rangeM, float beam)
    {
        if (float.IsNaN(rangeM) || float.IsNaN(beam) || rangeM <= 0f) return 0f;
        float reference = Mathf.Max(1f, rangeReferenceMeters?.Value ?? 6000f);
        float minRange = Mathf.Max(0f, minimumRangeFactor?.Value ?? 0.2f);
        float maxRange = Mathf.Max(minRange, maximumRangeFactor?.Value ?? 1.3f);
        float range = Mathf.Clamp(rangeM / reference, minRange, maxRange);
        float aspectFloor = Mathf.Clamp01(beamAspectFloor?.Value ?? 0.35f);
        float aspectWeight = Mathf.Clamp01(beamAspectWeight?.Value ?? 0.65f);
        float aspect = Mathf.Clamp01(aspectFloor + aspectWeight * Mathf.Clamp01(beam));
        float cap = Mathf.Clamp01(maximumChance?.Value ?? 0.45f);
        float floor = Mathf.Min(cap, Mathf.Clamp01(minimumChance?.Value ?? 0.03f));
        float chance = Mathf.Clamp((baseChanceScale?.Value ?? 0.36f) * range * aspect, floor, cap);

        // Distance is the 0.35-compatible proxy for terminal lock strength: close threats
        // receive only the configured fraction; the penalty fades smoothly at longer range.
        float terminalStart = Mathf.Max(0f, terminalStartRangeMeters?.Value ?? 2000f);
        float terminalFull = Mathf.Max(terminalStart + 1f, terminalFullEffectRangeMeters?.Value ?? 6000f);
        float terminalProgress = Mathf.InverseLerp(terminalStart, terminalFull, rangeM);
        float terminalFloor = Mathf.Clamp01(closeRangeChanceMultiplier?.Value ?? 0.5f);
        float terminalFactor = Mathf.Lerp(terminalFloor, 1f, Mathf.SmoothStep(0f, 1f, terminalProgress));
        return chance * terminalFactor;
    }

    public static bool Refilled(bool wasPending, bool pending, int flaresBefore, int flaresNow) =>
        (wasPending && !pending) || flaresNow > flaresBefore;
}


