using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using CaliMods.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.DropOffBoxes;

/// <summary>
/// "Drop off boxes in every mode": the job maps' drop off boxes (<c>DropOffBox</c>: unlock for ₡250,
/// put loot in, it's sent to the truck) are gated behind the world reward <c>"dropOffBoxReward"</c>
/// (picked after a victory; endless mode has <c>allWorldRewardsUnlocked</c>). When a map is ready,
/// the host's <c>DropOffBox.Update</c> calls <c>RPC_SetOff()</c> (hides the box for everyone) if that
/// reward isn't unlocked. While this feature is on, the reward check made by the box counts as unlocked.
/// Only the box's own check is affected (other uses of the reward, e.g. the victory reward list, aren't).
/// Host-side: in co-op the host needs the mod; applied when a map loads.
///
/// Unlock cost: <c>DropOffBox.purchaseCost</c> (plain field, prefab value 250) is read by the player who
/// unlocks it, for the prompt (<c>FPP_Player.InteractSensorDetected</c>) and the payment
/// (<c>WM.RPC_AddMoney(-purchaseCost)</c>, shared money). We set it on every box from its <c>Start</c> and
/// when the setting changes; 0 = the box's own (game) value, kept per box. Since the unlocking player's
/// value is used, in co-op each player pays what their own setting says (no mod = game price).
/// </summary>
[HarmonyPatch]
internal static class DropOffBoxesFeature
{
    internal static ModFeature Feature;
    internal static ConfigEntry<int> UnlockCost;

    private sealed class OriginalCost { public int Value; }
    private static readonly ConditionalWeakTable<DropOffBox, OriginalCost> OriginalCosts = new();

    private static bool _inDropOffBoxUpdate;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, "Drop off boxes in every mode",
            "Drop off boxes (normally an endless-mode / victory reward) appear on job maps in standard mode too. " +
            "Applied when a map loads; in co-op only the host's setting counts.");

        UnlockCost = config.Bind(Feature.Name, "UnlockCost", 0,
            new ConfigDescription("Credits to pay to unlock a drop off box. 0 = game default (250).",
                new AcceptableValueRange<int>(0, 1000000)));
        Feature.AddNumberField(UnlockCost, "Unlock cost (credits)",
            "Credits to pay to unlock a drop off box. Empty or 0 = game default (250).",
            0, 1000000);

        UnlockCost.SettingChanged += (_, _) => ApplyCostToAll();
        Feature.Enabled.SettingChanged += (_, _) => ApplyCostToAll();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DropOffBox), "Start")]
    private static void AfterStart(DropOffBox __instance) =>
        PatchGuard.Run("Drop off box cost", () => ApplyCost(__instance));

    private static void ApplyCostToAll() => PatchGuard.Run("Drop off box cost", () =>
    {
        foreach (var box in Object.FindObjectsOfType<DropOffBox>(true))
            ApplyCost(box);
    });

    private static void ApplyCost(DropOffBox box)
    {
        if (box == null)
            return;
        var original = OriginalCosts.GetValue(box, b => new OriginalCost { Value = b.purchaseCost });
        int custom = Feature.IsOn() ? UnlockCost.Value : 0;
        box.purchaseCost = custom > 0 ? custom : original.Value;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DropOffBox), "Update")]
    private static void BeforeUpdate(DropOffBox __instance) => _inDropOffBoxUpdate = __instance.checkLoad;

    [HarmonyFinalizer, HarmonyPatch(typeof(DropOffBox), "Update")]
    private static void AfterUpdate() => _inDropOffBoxUpdate = false;

    [HarmonyPostfix, HarmonyPatch(typeof(VictoryManager), nameof(VictoryManager.CheckIfRewardUnlocked))]
    private static void AfterCheckIfRewardUnlocked(string rewardPref, ref bool __result)
    {
        if (__result || !_inDropOffBoxUpdate || !Feature.IsOn())
            return;
        if (rewardPref == "dropOffBoxReward")
            __result = true;
    }
}
