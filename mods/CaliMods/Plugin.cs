using BepInEx;
using BepInEx.Logging;
using CaliMods.Core;
using CaliMods.Features.CarryHandoff;
using CaliMods.Features.Cheats;
using CaliMods.Features.Chloroform;
using CaliMods.Features.DistractingDevice;
using CaliMods.Features.DropOffBoxes;
using CaliMods.Features.ExtraItemSlots;
using CaliMods.Features.GrapplingHook;
using CaliMods.Features.RequestItemHighlight;
using CaliMods.Features.Rideables;
using CaliMods.Features.SkillLeafletHighlight;
using CaliMods.Features.StoreSearch;
using CaliMods.UI;
using HarmonyLib;

namespace CaliMods;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInProcess("Crime Simulator.exe")]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;

    private void Awake()
    {
        Log = Logger;

        // Every feature binds its config entries and registers itself in the "Custom Mods" menu.
        RequestItemHighlightFeature.Register(Config);
        SkillLeafletHighlightFeature.Register(Config);
        DropOffBoxesFeature.Register(Config);
        ExtraItemSlotsFeature.Register(Config);
        StoreSearchFeature.Register(Config);
        GrapplingHookFeature.Register(Config);
        ChloroformFeature.Register(Config);
        DistractingDeviceFeature.Register(Config);
        RideablesFeature.Register(Config);
        CarryHandoffFeature.Register(Config);
        CheatMenu.Register();

        new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll(typeof(Plugin).Assembly);

        // The menu lives on its own DontDestroyOnLoad object: never rely on the plugin's
        // own GameObject surviving scene loads.
        CustomModsMenu.CreateHost();

        Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded ({FeatureRegistry.All.Count} features).");
    }
}
