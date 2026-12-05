using BepInEx.Configuration;
using CaliMods.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.ExtraItemSlots;

/// <summary>
/// "Extra item slots": adds N hotbar slots. The game computes the slot count in
/// <c>PlayerInventory.CheckSlots()</c> (on load, and when a skill is learned):
/// <c>availableSlots = 5 + skills.extraItemSlots + furnitureManager.extraItemSlots</c>, capped at 10,
/// then <c>SpawnItemSlots()</c> instantiates slots up to <c>availableSlots</c> (it never removes any).
/// A prefix on <c>SpawnItemSlots</c> (only called from CheckSlots, right after the value is recomputed)
/// adds N on top, up to <see cref="MaxTotalSlots"/>. Slots past 10 are reached with the scroll wheel
/// (number keys stop at 10). Saved slots are keyed by index, so they load as long as the slots exist.
/// Lowering N never takes slots away mid-game (that would hide and lose their items): it applies from
/// the next load, when the inventory is rebuilt. Per player (local inventory).
/// </summary>
[HarmonyPatch]
internal static class ExtraItemSlotsFeature
{
    internal const int MaxExtra = 10;
    internal const int MaxTotalSlots = 20;

    internal static ModFeature Feature;
    internal static ConfigEntry<int> ExtraSlots;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, "Extra item slots",
            "Adds extra hotbar slots on top of the game's (base 5 + skills + furniture). Slots past 10 are selected with the scroll wheel.");

        ExtraSlots = config.Bind(Feature.Name, "ExtraSlots", 0,
            new ConfigDescription($"Extra item slots (0 = no change, max {MaxExtra}; total capped at {MaxTotalSlots}). " +
                                  "Removing slots only applies after reloading the save.",
                new AcceptableValueRange<int>(0, MaxExtra)));
        Feature.AddNumberField(ExtraSlots, "Extra slots",
            $"0 = no change. Max {MaxExtra} (total {MaxTotalSlots}). New slots appear at once; removing slots applies after reloading the save.",
            0, MaxExtra);

        ExtraSlots.SettingChanged += (_, _) => Reapply();
        Feature.Enabled.SettingChanged += (_, _) => Reapply();
    }

    /// <summary>Re-runs the game's slot check so added slots appear immediately.</summary>
    private static void Reapply() => PatchGuard.Run("Extra item slots (apply)", () =>
    {
        var player = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (player != null && player.inventory != null && player.inventory.skills != null)
            player.inventory.CheckSlots();
    });

    [HarmonyPrefix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.SpawnItemSlots))]
    private static void BeforeSpawnItemSlots(PlayerInventory __instance)
    {
        // Never fewer than the slots that already exist: items in them would be unreachable and
        // DropAllItems (death) only drops slots below availableSlots.
        int existing = __instance.itemSlots != null ? __instance.itemSlots.Count : 0;
        int extra = Feature.IsOn() ? Mathf.Clamp(ExtraSlots.Value, 0, MaxExtra) : 0;
        int target = Mathf.Min(__instance.availableSlots + extra, MaxTotalSlots);
        __instance.availableSlots = Mathf.Max(target, Mathf.Min(existing, MaxTotalSlots), __instance.availableSlots);
    }
}
