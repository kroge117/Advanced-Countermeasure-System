using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace AdvancedCountermeasureSystem;

/// <summary>
/// Displays only live missile objects assigned to the local aircraft. Radar search and
/// tracking contacts are intentionally excluded from this threat display.
/// </summary>
internal sealed class RwrModule : MonoBehaviour
{
    private struct MissileThreat
    {
        internal Missile Missile;
        internal string Seeker;
    }

    private static ConfigEntry<bool> showOverlay;
    private static ConfigEntry<bool> playWarningSound;
    private static ConfigEntry<float> warningSoundVolume;
    private static GUIStyle headerStyle;
    private static GUIStyle rowStyle;
    private readonly Dictionary<int, MissileThreat> threats = new Dictionary<int, MissileThreat>();
    private Aircraft owner;
    private MissileWarning missileWarning;
    private bool soundUnavailableLogged;

    internal static void Bind(ConfigFile config)
    {
        const string section = "RWR";
        showOverlay = config.Bind(section, "ShowMissileWarningPanel", true,
            "Show the ACS panel for live missile objects assigned to the player's aircraft.");
        playWarningSound = config.Bind(section, "PlayAssignmentWarningSound", true,
            "Replay an available native RWR warning cue when a missile is first assigned to the player's aircraft.");
        warningSoundVolume = config.Bind(section, "AssignmentWarningVolume", 0.65f,
            new ConfigDescription("Volume for the optional early missile assignment cue.", new AcceptableValueRange<float>(0f, 1f)));
    }

    private void Update()
    {
        Aircraft local = null;
        if (GameManager.GetLocalAircraft(out Aircraft current) && current != null && !current.disabled) local = current;
        if (owner != local) Attach(local);
        PruneThreats();
    }

    internal void RegisterMissileTarget(Aircraft aircraft, Missile missile)
    {
        if (aircraft == null || missile == null || missile.disabled || !GameManager.IsLocalAircraft(aircraft)) return;
        if (owner != aircraft) Attach(aircraft);
        if (!IsAssignedThreat(missile)) return;

        int id = missile.GetInstanceID();
        if (threats.ContainsKey(id)) return;
        threats[id] = new MissileThreat { Missile = missile, Seeker = GetSeekerLabel(missile) };
        PlayAssignmentCue();
    }

    internal void ResetForScene() => Attach(null);

    private void OnDestroy() => ResetForScene();

    private void Attach(Aircraft aircraft)
    {
        if (missileWarning != null)
        {
            missileWarning.onMissileWarning -= OnNativeMissileWarning;
            missileWarning.offMissileWarning -= OnNativeMissileWarningOff;
        }

        owner = aircraft;
        missileWarning = null;
        threats.Clear();
        soundUnavailableLogged = false;
        if (owner == null) return;

        // Native missile warnings are retained as a fallback confirmation path, but
        // ordinary radar contacts are not subscribed to or shown by this module.
        missileWarning = owner.GetMissileWarningSystem();
        if (missileWarning != null)
        {
            missileWarning.onMissileWarning += OnNativeMissileWarning;
            missileWarning.offMissileWarning += OnNativeMissileWarningOff;
        }
    }

    private void OnNativeMissileWarning(MissileWarning.OnMissileWarning warning)
    {
        RegisterMissileTarget(owner, warning.missile);
    }

    private void OnNativeMissileWarningOff(MissileWarning.OffMissileWarning warning)
    {
        // Native warning range/audio can end before the missile stops targeting the
        // aircraft. Live assignment state below is authoritative for panel removal.
        PruneThreats();
    }

    private bool IsAssignedThreat(Missile missile)
    {
        return owner != null && missile != null && !missile.disabled
            && missile.targetID == owner.persistentID;
    }

    private void PruneThreats()
    {
        if (owner == null)
        {
            threats.Clear();
            return;
        }

        var expired = new List<int>();
        foreach (KeyValuePair<int, MissileThreat> pair in threats)
            if (!IsAssignedThreat(pair.Value.Missile)) expired.Add(pair.Key);
        foreach (int id in expired) threats.Remove(id);
    }

    private static string GetSeekerLabel(Missile missile)
    {
        string seeker = missile.GetSeekerType().ToString();
        if (string.IsNullOrWhiteSpace(seeker)) return "MISSILE";
        seeker = seeker.Trim().ToUpperInvariant();
        if (seeker.Contains("SARH")) return "SARH";
        if (seeker.Contains("ARH")) return "ARH";
        if (seeker.Contains("RADAR")) return "RADAR";
        return seeker;
    }

    private void PlayAssignmentCue()
    {
        if (playWarningSound == null || !playWarningSound.Value || owner == null) return;
        float volume = Mathf.Clamp01(warningSoundVolume != null ? warningSoundVolume.Value : 0.65f);
        if (volume <= 0f) return;

        MissileWarning warning = missileWarning != null ? missileWarning : owner.GetMissileWarningSystem();
        AudioSource[] sources = warning != null ? warning.GetComponentsInChildren<AudioSource>(true) : Array.Empty<AudioSource>();
        foreach (AudioSource source in sources)
        {
            if (source == null || source.clip == null) continue;
            source.PlayOneShot(source.clip, volume);
            return;
        }

        if (!soundUnavailableLogged)
        {
            Plugin.Log?.LogWarning("ACS could not find a native RWR AudioClip for the optional early assignment cue. The missile panel remains active; disable PlayAssignmentWarningSound to silence this notice.");
            soundUnavailableLogged = true;
        }
    }

    private void OnGUI()
    {
        if (showOverlay == null || !showOverlay.Value || owner == null || threats.Count == 0) return;

        var countsBySeeker = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (MissileThreat threat in threats.Values)
        {
            string label = threat.Seeker ?? "MISSILE";
            countsBySeeker.TryGetValue(label, out int count);
            countsBySeeker[label] = count + 1;
        }

        const float width = 250f;
        float rowCount = Math.Min(3, countsBySeeker.Count) + (countsBySeeker.Count > 3 ? 1 : 0);
        float height = 36f + rowCount * 20f;
        float x = 18f;
        float y = 18f;
        Color prior = GUI.color;
        GUI.color = new Color(0.035f, 0.045f, 0.055f, 0.88f);
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.16f, 0.12f, 1f);
        GUI.DrawTexture(new Rect(x, y, 5f, height), Texture2D.whiteTexture);

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleLeft };
        }
        GUI.color = new Color(1f, 0.25f, 0.18f, 1f);
        GUI.Label(new Rect(x + 15f, y + 6f, width - 26f, 22f), "MISSILE WARNING  |  " + threats.Count + " ACTIVE", headerStyle);

        GUI.color = Color.white;
        int row = 0;
        int shownThreats = 0;
        foreach (KeyValuePair<string, int> pair in countsBySeeker)
        {
            if (row == 3) break;
            GUI.Label(new Rect(x + 15f, y + 28f + row * 20f, width - 26f, 20f), pair.Key + "  x" + pair.Value + "  INBOUND", rowStyle);
            shownThreats += pair.Value;
            row++;
        }
        if (threats.Count > shownThreats)
        {
            GUI.Label(new Rect(x + 15f, y + 28f + row * 20f, width - 26f, 20f), "+" + (threats.Count - shownThreats) + " ADDITIONAL THREATS", rowStyle);
        }
        GUI.color = prior;
    }
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.LockedByMissile))]
internal static class RwrMissileRegistrationPatch
{
    private static void Postfix(Aircraft __instance, Missile missile)
    {
        try { Plugin.Rwr?.RegisterMissileTarget(__instance, missile); }
        catch (Exception e) { Plugin.Log?.LogWarning("ACS RWR missile registration observer failed: " + e.Message); }
    }
}
