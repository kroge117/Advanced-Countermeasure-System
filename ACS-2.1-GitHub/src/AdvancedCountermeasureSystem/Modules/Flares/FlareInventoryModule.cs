using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace AdvancedCountermeasureSystem;

/// <summary>Applies the configured total to native flare ejectors so storage, firing and rearming agree.</summary>
internal static class FlareInventoryModule
{
    private static ConfigEntry<int> capacity;
    internal static int Capacity => capacity?.Value ?? 120;

    internal static void Bind(ConfigFile config)
    {
        capacity = config.Bind("Ammunition", "FlareCapacity", 120,
            new ConfigDescription("Total flare rounds carried by the local aircraft, split across supported flare ejectors.", new AcceptableValueRange<int>(1, 2000)));
    }

    internal static void ApplyCapacity(FlareEjector[] flares)
    {
        var supported = new List<FlareEjector>();
        foreach (FlareEjector flare in flares)
            if (flare != null && flare.GetMaxAmmo() > 0) supported.Add(flare);
        if (supported.Count == 0) return;

        int totalCapacity = Capacity;
        int each = totalCapacity / supported.Count;
        int remainder = totalCapacity % supported.Count;
        for (int i = 0; i < supported.Count; i++)
        {
            int maximum = each + (i < remainder ? 1 : 0);
            if (!NativeFields.Set(supported[i], "maxAmmo", maximum))
                throw new MissingFieldException(typeof(FlareEjector).FullName, "maxAmmo");
            supported[i].ammo = maximum;
        }
    }
}

