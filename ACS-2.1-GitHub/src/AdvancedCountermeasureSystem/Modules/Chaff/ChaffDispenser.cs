using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace AdvancedCountermeasureSystem;

/// <summary>
/// Port of BoscaliSummer.Features.Cockpit.Runtime.ChaffDispenser.
/// Scene service/module and asset/network integration are adapted for a standalone plugin.
/// </summary>
internal sealed class ChaffDispenser : MonoBehaviour
{
    private const string DisplayName = "Chaff";
    private const string HudDisplayName = "CHAFF";
    private const float ServiceSeconds = 0.5f, BundleDrag = 0.02f;
    private struct SeductionState
    {
        internal float NextCheckAt;
        internal float ExpiresAt;
        internal int Attempts;
    }
    private struct DisruptionState
    {
        internal PersistentID OriginalTarget;
        internal float ExpiresAt;
    }
    private static readonly Dictionary<int, SeductionState> MissileSeduction = new Dictionary<int, SeductionState>();
    private static readonly Dictionary<int, DisruptionState> DisruptedMissiles = new Dictionary<int, DisruptionState>();
    private static float nextSeductionPrune;
    private Aircraft owner;
    private Mounted mine;
    private GameObject bundleHolder, bundle;
    private readonly ChaffVisuals visuals = new ChaffVisuals();
    private float salvoUntil, nextFire, nextService;
    private Sprite flareIcon;
    private Sprite radarEcmIcon;
    private int heldFrame = -10;
    private ChaffEjector ejector => mine?.Ejector;

    public bool Fitted => ejector != null;
    public int Ammo => ejector != null ? ejector.ammo : 0;
    public int MaxAmmo => ejector != null ? NativeFields.Get<int>(ejector, "maxAmmo") : 0;
    public static int Seduced { get; private set; }
    public bool Selected { get; private set; }

    private sealed class Mounted
    {
        internal Aircraft Owner;
        internal ChaffEjector Ejector;
        internal FlareEjector[] Flares;
        private int flaresBefore;
        private bool rearmPending;
        internal void Service()
        {
            int flaresNow = 0;
            foreach (FlareEjector flare in Flares) if (flare != null) flaresNow += flare.GetAmmo();
            bool pending = Owner.HasRequestedRearm;
            int maxAmmo = NativeFields.Get<int>(Ejector, "maxAmmo");
            if (Ejector.ammo < maxAmmo && ChaffRules.Refilled(rearmPending, pending, flaresBefore, flaresNow)) Ejector.ammo = maxAmmo;
            rearmPending = pending;
            flaresBefore = flaresNow;
        }
    }

    public bool TakeNext(CountermeasureManager manager)
    {
        if (ejector == null || owner == null || manager != owner.countermeasureManager) return false;
        if (Selected) { Selected = false; return false; }
        if (!ChaffRules.NextIsChaff(manager.activeIndex ?? byte.MaxValue, manager.StationCount)) return false;
        if (owner.countermeasureTrigger) owner.Countermeasures(false, manager.activeIndex);
        Selected = true;
        ShowSelected();
        return true;
    }

    public bool TakeTrigger(Aircraft aircraft, bool active)
    {
        if (!Selected || !active || aircraft != owner) return false;
        heldFrame = Time.frameCount;
        return true;
    }

    public Countermeasure SelectedFor(CountermeasureManager manager) =>
        Selected && owner != null && manager == owner.countermeasureManager ? ejector : null;

    internal bool ShouldRefreshNativeSelection(CountermeasureManager manager) =>
        !Selected && owner != null && manager == owner.countermeasureManager;

    public void Deselect() => Selected = false;

    private void ShowSelected()
    {
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        if (hud == null || ejector == null || hud.aircraft != owner) return;
        hud.DisplayCountermeasures(HudDisplayName, RadarEcmIcon(), ejector.ammo);
        hud.DisplayCountermeasureAmmo(ejector.ammo);
    }

    internal void PresentChaffHud(ref string label, ref Sprite icon)
    {
        if (!Selected || owner == null) return;
        label = HudDisplayName;
        Sprite ecm = RadarEcmIcon();
        if (ecm != null) icon = ecm;
    }

    internal void PresentChaffHud(ref string label, ref Sprite icon, ref int displayedAmmo)
    {
        if (!Selected || ejector == null) return;
        PresentChaffHud(ref label, ref icon);
        displayedAmmo = ejector.ammo;
    }

    internal void PresentChaffAmmo(ref int displayedAmmo)
    {
        if (Selected && ejector != null) displayedAmmo = ejector.ammo;
    }

    private Sprite RadarEcmIcon()
    {
        CountermeasureManager manager = owner != null ? owner.countermeasureManager : null;
        if (manager != null && manager.TryGetRadarJammer(out RadarJammer jammer) && jammer != null)
            radarEcmIcon = jammer.displayImage;
        return radarEcmIcon != null ? radarEcmIcon : flareIcon;
    }

    public void Configure(KeyCode chaffKey) => Plugin.ChaffKey = chaffKey;

    public void Pop()
    {
        if (ejector != null && owner != null && !owner.disabled && owner.radarAlt >= 0.2f)
            salvoUntil = Time.timeSinceLevelLoad + ChaffRules.SalvoSeconds;
    }

    public void ResetForScene()
    {
        Drop();
        if (bundleHolder != null) Destroy(bundleHolder);
        bundleHolder = null;
        bundle = null;
        visuals.Clear();
        Seduced = 0;
        MissileSeduction.Clear();
        DisruptedMissiles.Clear();
        nextSeductionPrune = 0f;
    }

    private void OnDestroy() => ResetForScene();

    private void Update()
    {
        float now = Time.timeSinceLevelLoad;
        if (now >= nextService) { nextService = now + ServiceSeconds; ServiceAll(); }
        if (!GameManager.GetLocalAircraft(out Aircraft aircraft) || aircraft == null || aircraft.disabled) return;
        if (aircraft != owner) Fit(aircraft);
        if (ejector == null) return;
        if (KeyPressed()) Pop();
        bool chosen = Selected && Time.frameCount - heldFrame <= 1;
        if (!ChaffRules.ShouldRun(now < salvoUntil, chosen, ejector.ammo) || now < nextFire) return;
        nextFire = now + ChaffRules.Interval;
        ejector.Fire();
        // Boscali Tell(aircraft) is intentionally omitted: see README multiplayer note.
        if (NativeFields.IsServerOrSinglePlayer()) Seduce(aircraft, false);
        aircraft.RequestRearm();
        CountermeasureManager manager = aircraft.countermeasureManager;
        if (Selected) ShowSelected();
        else if (manager != null && manager.activeIndex.HasValue) manager.UpdateHUD();
    }

    private void ServiceAll()
    {
        if (ejector == null || owner == null) return;
        mine.Service();
        if (Selected) ShowSelected();
    }

    private bool KeyPressed()
    {
        KeyCode key = Plugin.ChaffKey;
        return key != KeyCode.None && Input.GetKeyDown(key) && !NativeFields.StaticBool("GameplayUI", "GameIsPaused") && !NativeFields.StaticBool("InputFieldChecker", "InsideInputField");
    }

    private static void Seduce(Aircraft aircraft, bool remote)
    {
        List<Missile> known = null;
        if (remote)
        {
            known = new List<Missile>();
            foreach (Unit unit in UnitRegistry.allUnits)
                if (unit is Missile missile && missile.targetID == aircraft.persistentID) known.Add(missile);
        }
        else
        {
            MissileWarning warning = aircraft.GetMissileWarningSystem();
            if (warning != null) known = warning.knownMissiles;
        }
        Vector3 track = aircraft.rb != null ? aircraft.rb.linearVelocity.normalized : aircraft.transform.forward;
        float now = Time.timeSinceLevelLoad;
        for (int i = 0; known != null && i < known.Count; i++)
        {
            Missile m = known[i];
            if (m == null || m.disabled || m.targetID != aircraft.persistentID || !ChaffRules.IsRadarSeeker(m.GetSeekerType())) continue;
            if (!BeginMissileSeductionCheck(m, now, out float repeatChanceScale)) continue;
            Vector3 los = aircraft.transform.position - m.transform.position;
            float beam = 1f - Mathf.Abs(Vector3.Dot(los.normalized, track));
            float chance = ChaffRules.SeduceChance(los.magnitude, beam) * repeatChanceScale;
            if (UnityEngine.Random.value >= chance) continue;
            try
            {
                object seeker = NativeFields.Get<object>(m, "seeker");
                if (seeker == null) continue;
                if (seeker is SARHSeeker) NativeFields.Set(seeker, "targetTransform", null);
                NativeFields.Set(seeker, "targetUnit", null);
                m.SetTarget(null);
                m.SetProxyFuse(null, null);
                DisruptedMissiles[m.GetInstanceID()] = new DisruptionState
                {
                    OriginalTarget = aircraft.persistentID,
                    ExpiresAt = now + ChaffRules.DisruptionSeconds
                };
                Seduced++;
                Plugin.Log?.LogInfo("Chaff: " + m.GetSeekerType() + " missile seduced at " + Mathf.RoundToInt(los.magnitude) + " m, beam " + beam.ToString("F2") + "; original target disruption " + ChaffRules.DisruptionSeconds.ToString("F2") + " s");
            }
            catch (Exception e) { Plugin.Log?.LogDebug("Chaff: seduction failed (" + e.Message + ")"); }
        }
    }

    private static bool BeginMissileSeductionCheck(Missile missile, float now, out float chanceScale)
    {
        chanceScale = 1f;
        if (now >= nextSeductionPrune)
        {
            var expired = new List<int>();
            foreach (var attempt in MissileSeduction)
                if (attempt.Value.ExpiresAt <= now) expired.Add(attempt.Key);
            foreach (int id in expired) MissileSeduction.Remove(id);
            nextSeductionPrune = now + 1f;
        }

        int missileId = missile.GetInstanceID();
        MissileSeduction.TryGetValue(missileId, out SeductionState state);
        if (state.ExpiresAt > now && now < state.NextCheckAt) return false;
        bool newExposure = state.ExpiresAt <= now;
        if (newExposure) state = new SeductionState();
        if (!newExposure && state.Attempts >= ChaffRules.MaxChecksPerExposure) return false;
        chanceScale = Mathf.Pow(ChaffRules.RepeatAttemptChanceRetention, state.Attempts);
        state.Attempts++;
        state.NextCheckAt = now + ChaffRules.RetryIntervalSeconds;
        if (newExposure) state.ExpiresAt = now + ChaffRules.ExposureWindowSeconds;
        MissileSeduction[missileId] = state;
        return true;
    }

    internal bool BlockSeductionReacquire(Missile missile, Unit target)
    {
        if (missile == null || target == null) return false;
        int missileId = missile.GetInstanceID();
        if (!DisruptedMissiles.TryGetValue(missileId, out DisruptionState disruption)) return false;
        if (Time.timeSinceLevelLoad >= disruption.ExpiresAt)
        {
            DisruptedMissiles.Remove(missileId);
            return false;
        }
        return target.persistentID == disruption.OriginalTarget;
    }

    private void Fit(Aircraft aircraft)
    {
        Drop();
        owner = aircraft;
        if (!GameManager.IsLocalAircraft(aircraft)) return;
        mine = Mount(aircraft);
        if (mine != null) flareIcon = mine.Ejector.displayImage;
    }

    private Mounted Mount(Aircraft aircraft)
    {
        GameObject go = null;
        try
        {
            FlareEjector[] flares = aircraft.GetComponentsInChildren<FlareEjector>(true);
            if (flares.Length == 0) return null;
            FlareInventoryModule.ApplyCapacity(flares);
            FlareEjector flare = flares[0];
            Array ports = NativeFields.GetArray(flare, "ejectionPoints");
            GameObject round = Bundle();
            if (ports == null || ports.Length == 0 || round == null) return null;
            Array chaffPorts = MakeChaffPorts(ports);
            int flaresMax = 0;
            foreach (FlareEjector f in flares) if (f != null) flaresMax += f.GetMaxAmmo();
            if (flaresMax <= 0) return null;
            int load = ChaffRules.ChaffCapacity;
            go = new GameObject("ACS / Chaff");
            go.transform.SetParent(aircraft.transform, false);
            ChaffEjector fitted = go.AddComponent<ChaffEjector>();
            fitted.displayName = DisplayName;
            fitted.displayImage = flare.displayImage;
            fitted.ammo = load;
            if (!NativeFields.Set(fitted, "maxAmmo", load))
                throw new MissingFieldException(typeof(ChaffEjector).FullName, "maxAmmo");
            NativeFields.Set(fitted, "ejectionPoints", chaffPorts);
            NativeFields.Set(fitted, "chaffPrefab", round);
            NativeFields.Set(fitted, "flareDoors", Array.CreateInstance(NativeFields.Field(typeof(ChaffEjector), "flareDoors").FieldType.GetElementType(), 0));
            NativeFields.Copy(flare, fitted, "ejectionVelocity");
            NativeFields.Copy(flare, fitted, "ejectionVelocityVariance");
            NativeFields.Copy(flare, fitted, "ejectionSound");
            NativeFields.Copy(flare, fitted, "ejectionVolume");
            NativeFields.Set(fitted, "ejectionInterval", ChaffRules.Interval * 0.5f);
            NativeFields.Set(fitted, "ejectionGrouping", ChaffRules.Grouping);
            fitted.aircraft = aircraft;
            var mounted = new Mounted { Owner = aircraft, Ejector = fitted, Flares = flares };
            mounted.Service();
            aircraft.countermeasureManager?.UpdateHUD();
            return mounted;
        }
        catch (Exception e)
        {
            Plugin.Log?.LogWarning("Chaff dispenser not fitted (" + e.Message + ")");
            if (go != null) Destroy(go);
            return null;
        }
    }

    private static Array MakeChaffPorts(Array ports)
    {
        Type chaffPort = NativeFields.Field(typeof(ChaffEjector), "ejectionPoints").FieldType.GetElementType();
        Array result = Array.CreateInstance(chaffPort, ports.Length);
        for (int i = 0; i < ports.Length; i++)
        {
            object item = Activator.CreateInstance(chaffPort, true);
            object source = ports.GetValue(i);
            foreach (FieldInfo field in chaffPort.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                FieldInfo old = NativeFields.Field(source.GetType(), field.Name);
                if (old != null && field.FieldType.IsAssignableFrom(old.FieldType)) field.SetValue(item, old.GetValue(source));
            }
            result.SetValue(item, i);
        }
        return result;
    }

    private GameObject Bundle()
    {
        if (bundle != null) return bundle;
        if (Datum.origin == null) return null;
        bundleHolder = new GameObject("ACS / Bundle Holder");
        bundleHolder.SetActive(false);
        bundleHolder.transform.SetParent(transform, false);
        var go = new GameObject("ACS Chaff Bundle");
        go.transform.SetParent(bundleHolder.transform, false);
        ParticleSystem particles = go.AddComponent<ParticleSystem>();
        visuals.Configure(particles, Datum.origin, ChaffRules.BundleSeconds);
        RadarChaff chaff = go.AddComponent<RadarChaff>();
        NativeFields.Set(chaff, "chaffTime", ChaffRules.BundleSeconds);
        NativeFields.Set(chaff, "drag", BundleDrag);
        NativeFields.Set(chaff, "chaffParticles", particles);
        bundle = go;
        return bundle;
    }

    private void Drop()
    {
        if (ejector != null) Destroy(ejector.gameObject);
        mine = null;
        owner = null;
        Selected = false;
        flareIcon = null;
        radarEcmIcon = null;
        salvoUntil = nextFire = nextService = 0f;
    }
}



