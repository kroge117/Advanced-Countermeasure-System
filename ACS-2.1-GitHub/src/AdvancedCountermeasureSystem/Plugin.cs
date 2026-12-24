using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AdvancedCountermeasureSystem;

[BepInPlugin("advancedcountermeasuresystem.nuclearoption", "Advanced Countermeasure System (ACS)", "2.1.0")]
public sealed class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;
    internal static ChaffDispenser Dispenser;
    internal static RwrModule Rwr;
    internal static KeyCode ChaffKey;
    private Harmony harmony;

    private void Awake()
    {
        Log = Logger;
        ChaffKey = Config.Bind("Input", "ChaffKey", KeyCode.None, "Optional key to dispense chaff while chaff is selected.").Value;
        FlareInventoryModule.Bind(Config);
        ChaffRules.Bind(Config);
        RwrModule.Bind(Config);
        Dispenser = gameObject.AddComponent<ChaffDispenser>();
        Rwr = gameObject.AddComponent<RwrModule>();
        SceneManager.sceneLoaded += SceneLoaded;
        SceneManager.sceneUnloaded += SceneUnloaded;
        harmony = new Harmony("advancedcountermeasuresystem.nuclearoption");
        harmony.PatchAll(Assembly.GetExecutingAssembly());
        Logger.LogInfo("Advanced Countermeasure System (ACS) 2.1.0 loaded for Nuclear Option 0.35.");
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneUnloaded -= SceneUnloaded;
        if (Dispenser != null) Dispenser.ResetForScene();
        if (Rwr != null) Rwr.ResetForScene();
        harmony?.UnpatchSelf();
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Dispenser?.ResetForScene();
        Rwr?.ResetForScene();
    }

    private static void SceneUnloaded(Scene scene)
    {
        Dispenser?.ResetForScene();
        Rwr?.ResetForScene();
    }
}
