using HarmonyLib;

namespace AdvancedCountermeasureSystem;

// The target is cleared by ChaffDispenser; this brief guard prevents only the original aircraft
// from being immediately assigned again while native missile guidance proceeds as usual.
[HarmonyPatch(typeof(Missile), nameof(Missile.SetTarget))]
internal static class ChaffMissileReacquirePatch
{
    private static bool Prefix(Missile __instance, Unit target)
    {
        return Plugin.Dispenser == null || !Plugin.Dispenser.BlockSeductionReacquire(__instance, target);
    }
}
