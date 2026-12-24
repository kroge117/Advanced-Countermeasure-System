using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AdvancedCountermeasureSystem;

// Selection is virtualized for chaff, while all display writes are translated in one place.
[HarmonyPatch(typeof(CountermeasureManager), nameof(CountermeasureManager.NextCountermeasure))]
internal static class CountermeasureNextPatch
{
    private static bool Prefix(CountermeasureManager __instance)
    {
        try { return !(Plugin.Dispenser != null && Plugin.Dispenser.isActiveAndEnabled && Plugin.Dispenser.TakeNext(__instance)); }
        catch (System.Exception e) { Plugin.Log?.LogWarning("ACS countermeasure selection patch failed: " + e); return true; }
    }

    private static void Postfix(CountermeasureManager __instance)
    {
        if (Plugin.Dispenser == null || !Plugin.Dispenser.ShouldRefreshNativeSelection(__instance)) return;
        Countermeasure active = __instance.GetActiveCountermeasure();
        if (active != null) active.UpdateHUD();
    }
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.Countermeasures))]
internal static class CountermeasureTriggerPatch
{
    private static bool Prefix(Aircraft __instance, bool active)
    {
        try { return !(Plugin.Dispenser != null && Plugin.Dispenser.isActiveAndEnabled && Plugin.Dispenser.TakeTrigger(__instance, active)); }
        catch (System.Exception e) { Plugin.Log?.LogWarning("ACS countermeasure trigger patch failed: " + e); return true; }
    }
}

[HarmonyPatch(typeof(CountermeasureManager), nameof(CountermeasureManager.GetActiveCountermeasure))]
internal static class CountermeasureActivePatch
{
    private static void Postfix(CountermeasureManager __instance, ref Countermeasure __result)
    {
        if (Plugin.Dispenser == null || !Plugin.Dispenser.isActiveAndEnabled) return;
        Countermeasure chaff = Plugin.Dispenser.SelectedFor(__instance);
        if (chaff != null) __result = chaff;
    }
}

[HarmonyPatch(typeof(CountermeasureManager), nameof(CountermeasureManager.TryGetActiveCountermeasure))]
internal static class CountermeasureActive3dPatch
{
    private static void Postfix(CountermeasureManager __instance, ref Countermeasure countermeasure, ref bool __result)
    {
        if (Plugin.Dispenser == null || !Plugin.Dispenser.isActiveAndEnabled) return;
        Countermeasure chaff = Plugin.Dispenser.SelectedFor(__instance);
        if (chaff == null) return;
        countermeasure = chaff;
        __result = true;
    }
}

[HarmonyPatch]
internal static class CountermeasureHudAmmoPresentationPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(CombatHUD), nameof(CombatHUD.DisplayCountermeasures), new[] { typeof(string), typeof(Sprite), typeof(int) });
    private static void Prefix(ref string countermeasureName, ref Sprite displayImage, ref int ammo)
    {
        if (Plugin.Dispenser != null && Plugin.Dispenser.isActiveAndEnabled)
            Plugin.Dispenser.PresentChaffHud(ref countermeasureName, ref displayImage, ref ammo);
    }
}

[HarmonyPatch]
internal static class CountermeasureHudUsePresentationPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(CombatHUD), nameof(CombatHUD.DisplayCountermeasures), new[] { typeof(string), typeof(Sprite), typeof(bool) });
    private static void Prefix(ref string countermeasureName, ref Sprite displayImage)
    {
        if (Plugin.Dispenser != null && Plugin.Dispenser.isActiveAndEnabled)
            Plugin.Dispenser.PresentChaffHud(ref countermeasureName, ref displayImage);
    }
}

[HarmonyPatch]
internal static class CountermeasureHudAmmoCountPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(CombatHUD), nameof(CombatHUD.DisplayCountermeasureAmmo), new[] { typeof(int) });
    private static void Prefix(ref int ammo)
    {
        if (Plugin.Dispenser != null && Plugin.Dispenser.isActiveAndEnabled)
            Plugin.Dispenser.PresentChaffAmmo(ref ammo);
    }
}
